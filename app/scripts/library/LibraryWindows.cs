// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;
using Bones.Core;
using Bones.Core.Import;
using Bones.Core.Library;
using Godot;

namespace Bones.Library;

/// <summary>Small helpers the library windows share.</summary>
internal static class Ui
{
    public static Label Text(string text, int size = 15, bool dim = false)
    {
        Label label = new() { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        Bones.Ui.Look.FontSize(label, size);
        if (dim) label.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
        return label;
    }

    public static Button Button(string text, string tip, Action pressed, float width = 0f)
    {
        Button button = new() { Text = text, TooltipText = Bones.Ui.Tips.Text(tip), CustomMinimumSize = new Vector2(width, 40f), FocusMode = Control.FocusModeEnum.None };
        Bones.Ui.Look.FontSize(button, 15);
        button.Pressed += pressed;
        return button;
    }

    public static MarginContainer Padded(Control content, int margin = 16)
    {
        MarginContainer box = new();
        box.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        foreach (string side in new[] { "margin_left", "margin_top", "margin_right", "margin_bottom" }) box.AddThemeConstantOverride(side, margin);
        box.AddChild(content);
        return box;
    }
}

/// <summary>
/// The model folders: the folders on this computer that scans are read
/// from. Folders are added here, with or without the folders inside
/// them; what is in them is read automatically.
/// </summary>
public partial class ModelFoldersWindow : Window
{
    /// <summary>The list of folders or one of their settings was changed here.</summary>
    public event Action? FoldersChanged;
    /// <summary>The person asked for the folders to be read now.</summary>
    public event Action? ReadWanted;

    /// <summary>True for people building the content, who may mark a folder as feeding the pack.</summary>
    public bool ForBuilders { get; set; }

    private LibraryState _state = new();
    private VBoxContainer _rows = null!;
    private CheckBox _subfolders = null!, _forPack = null!, _realBone = null!;
    private OptionButton _units = null!;
    private LineEdit _leaveOut = null!, _method = null!;
    private Label _progress = null!, _log = null!;
    private Button _add = null!, _read = null!;
    private FileDialog _chooser = null!;
    private Control _builderRow = null!;
    private bool _busy;

    private static readonly (string Label, string Unit)[] UnitChoices = { ("millimetres", "mm"), ("centimetres", "cm"), ("metres", "m"), ("inches", "in") };

    public ModelFoldersWindow()
    {
        Title = "Model folders";
        Size = new Vector2I(980, 680);
        MinSize = new Vector2I(760, 480);
        Exclusive = true;
        Unresizable = false;
        Transient = true;
        Visible = false;
        CloseRequested += Hide;
    }

    public override void _Ready()
    {
        Panel backing = new();
        backing.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(backing);
        VBoxContainer column = new();
        column.AddThemeConstantOverride("separation", 10);
        AddChild(Ui.Padded(column));

        column.AddChild(Ui.Text("Scans kept in folders on this computer are read in from here. Add a folder and the app reads every scan file in it "
            + "(OBJ, PLY, STL, GLB, glTF), works out which bone each one is from its name, and lists it with that bone. A model still in the .zip archive it was downloaded as "
            + "is read too: the archive is unpacked into a folder beside it, with its name, and the scan files inside are read from there. A scan it cannot place goes under "
            + "\"Unknown bones\" in the bone list, where you can assign it. Folders are read again each time the app starts, so new files come in on their own. "
            + "These are your own scans, for your own use: they stay on this computer and are not part of the collection that comes with the app. Your files are never changed; the folder an archive is unpacked into is the only thing added.", 14, dim: true));

        ScrollContainer scroll = new() { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        column.AddChild(scroll);
        _rows = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _rows.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(_rows);

        column.AddChild(new HSeparator());
        HBoxContainer adding = new();
        adding.AddThemeConstantOverride("separation", 12);
        column.AddChild(adding);
        _subfolders = new CheckBox { Text = "Include the folders inside it", ButtonPressed = true, FocusMode = Control.FocusModeEnum.None,
            TooltipText = Bones.Ui.Tips.Text("Read scan files and archives in every folder below the one you add, however deep. Untick to read only the files and archives directly in it") };
        adding.AddChild(_subfolders);
        adding.AddChild(new Label { Text = "Files are in", TooltipText = Bones.Ui.Tips.Text("The units the files' measurements are in. Scans are kept in millimetres"), MouseFilter = Control.MouseFilterEnum.Stop });
        _units = new OptionButton { FocusMode = Control.FocusModeEnum.None, TooltipText = Bones.Ui.Tips.Text("The units the files' measurements are in. A file that states its own units uses those. Scans whose file states none are marked as not confirmed until someone checks them: open one and press Scale not confirmed") };
        foreach ((string label, _) in UnitChoices) _units.AddItem(label);
        adding.AddChild(_units);
        _leaveOut = new LineEdit { PlaceholderText = "Leave out names containing… (commas between)", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            TooltipText = Bones.Ui.Tips.Text("Files whose name or folder contains any of these words are not read. For example: plastic, cast, draft") };
        adding.AddChild(_leaveOut);
        _add = Ui.Button("Add a folder…", "Choose a folder on this computer to read scans from", () => _chooser.PopupCentered(), 150f);
        adding.AddChild(_add);

        HBoxContainer builder = new();
        builder.AddThemeConstantOverride("separation", 12);
        _builderRow = builder;
        column.AddChild(builder);
        _forPack = new CheckBox { Text = "For the pack", FocusMode = Control.FocusModeEnum.None,
            TooltipText = Bones.Ui.Tips.Text("Content builders only. Scans from the folder you add go into the pack that ships, when the bone is settled by the name and a credits file in the folder gives each scan "
                + "a credit line with a licence that allows sale and changes. Everything else from the folder is kept as your own scan, with the reason") };
        builder.AddChild(_forPack);
        _realBone = new CheckBox { Text = "Everything in it is a scan of real bone", FocusMode = Control.FocusModeEnum.None,
            TooltipText = Bones.Ui.Tips.Text("Your statement, made once for the whole folder, that it holds only scans of real bone: no casts, plastic models or drawings. Nothing goes into the pack without it. "
                + "Use the leave-out words for anything in the folder that is not") };
        builder.AddChild(_realBone);
        _method = new LineEdit { PlaceholderText = "How the bones were scanned (for the pack's records)", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            TooltipText = Bones.Ui.Tips.Text("Surface scan, CT or micro-CT, as the source states it. Recorded with each scan that goes into the pack") };
        builder.AddChild(_method);

        HBoxContainer reading = new();
        reading.AddThemeConstantOverride("separation", 12);
        column.AddChild(reading);
        _read = Ui.Button("Read the folders now", "Look in every folder for scan files not read yet, and read them", () => ReadWanted?.Invoke(), 200f);
        reading.AddChild(_read);
        _progress = Ui.Text("", 14);
        reading.AddChild(_progress);
        reading.AddChild(Ui.Button("Close", "Close this window. Reading carries on", Hide, 100f));
        _log = Ui.Text("", 13, dim: true);
        _log.MaxLinesVisible = 6;
        column.AddChild(_log);

        _chooser = new FileDialog { Unresizable = false, FileMode = FileDialog.FileModeEnum.OpenDir, Access = FileDialog.AccessEnum.Filesystem, Title = "Choose a folder of scans", Size = new Vector2I(900, 600) };
        _chooser.DirSelected += path => AddFolder(path);
        AddChild(_chooser);
        Fill();
    }

    /// <summary>Show the folders and what has been read from them.</summary>
    public void Show(LibraryState state, bool busy, string progress)
    {
        _state = state;
        _busy = busy;
        if (_rows == null) return;
        _progress.Text = progress;
        Fill();
    }

    /// <summary>Only the line that says how reading is going.</summary>
    public void SetProgress(string progress, bool busy)
    {
        if (_progress == null) return;
        _progress.Text = progress;
        if (busy != _busy) { _busy = busy; Fill(); }
    }

    /// <summary>Add a folder with the settings shown, as choosing it in the folder window does. Returns false if it is not a folder.</summary>
    public bool AddFolder(string path)
    {
        if (_busy) return false;
        ModelFolder folder = new()
        {
            Path = path,
            IncludeSubfolders = _subfolders.ButtonPressed,
            Units = UnitChoices[Math.Max(0, _units.Selected)].Unit,
            LeaveOut = _leaveOut.Text.Trim(),
            ForPack = ForBuilders && _forPack.ButtonPressed,
            RealBone = ForBuilders && _realBone.ButtonPressed,
            Method = ForBuilders ? _method.Text.Trim() : "",
        };
        if (!ModelLibrary.AddFolder(_state, folder)) return false;
        FoldersChanged?.Invoke();
        Fill();
        ReadWanted?.Invoke();
        return true;
    }

    /// <summary>Set the choices a folder is added with, as a person would before pressing "Add a folder…".</summary>
    public void SetChoices(bool includeSubfolders, string units = "mm", string leaveOut = "", bool forPack = false, bool realBone = false, string method = "")
    {
        _subfolders.ButtonPressed = includeSubfolders;
        _units.Select(Math.Max(0, Array.FindIndex(UnitChoices, u => u.Unit == units)));
        _leaveOut.Text = leaveOut;
        _forPack.ButtonPressed = forPack;
        _realBone.ButtonPressed = realBone;
        _method.Text = method;
    }

    /// <summary>Take a folder off the list. Scans already read from it stay.</summary>
    public void RemoveFolder(string path)
    {
        if (_busy || _state.Folders.RemoveAll(f => f.Path == path) == 0) return;
        FoldersChanged?.Invoke();
        Fill();
    }

    public int RowCount => _rows?.GetChildCount() ?? 0;
    public string LogText => _log?.Text ?? "";

    private void Fill()
    {
        foreach (Node child in _rows.GetChildren()) { _rows.RemoveChild(child); child.QueueFree(); }
        _builderRow.Visible = ForBuilders;
        _add.Disabled = _busy;
        _read.Disabled = _busy || _state.Folders.Count == 0;

        if (_state.Folders.Count == 0) _rows.AddChild(Ui.Text("No folders yet. Press \"Add a folder…\" below.", 15, dim: true));
        foreach (ModelFolder folder in _state.Folders)
        {
            string root = folder.Path.TrimEnd('\\', '/') + System.IO.Path.DirectorySeparatorChar;
            List<LibraryFile> files = _state.Files.Where(f => f.File.StartsWith(root, StringComparison.OrdinalIgnoreCase)).ToList();
            int read = files.Count(f => f.State == "read"), inPack = files.Count(f => f.State == "read" && f.InPack), failed = files.Count(f => f.State == "failed"), removed = files.Count(f => f.State == "removed");
            bool there = System.IO.Directory.Exists(folder.Path);

            PanelContainer card = new();
            HBoxContainer row = new();
            row.AddThemeConstantOverride("separation", 12);
            card.AddChild(Ui.Padded(row, 10));
            VBoxContainer about = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            row.AddChild(about);
            about.AddChild(Ui.Text(folder.Path, 16));
            string settings = (folder.IncludeSubfolders ? "with the folders inside it" : "this folder only") + $"  ·  files in {folder.Units}"
                + (folder.LeaveOut.Length > 0 ? $"  ·  leaving out: {folder.LeaveOut}" : "")
                + (folder.ForPack ? "  ·  for the pack" + (folder.RealBone ? " (declared real bone)" : " (not yet declared real bone)") : "");
            about.AddChild(Ui.Text(settings, 13, dim: true));
            string counts = !there ? "This folder cannot be found now. Its scans already read are still here."
                : read == 0 && failed == 0 && removed == 0 ? "Nothing read from it yet."
                : $"{read} scan{(read == 1 ? "" : "s")} read" + (inPack > 0 ? $" ({inPack} into the pack)" : "")
                    + (failed > 0 ? $"  ·  {failed} could not be read" : "") + (removed > 0 ? $"  ·  {removed} removed by you" : "");
            about.AddChild(Ui.Text(counts, 13, dim: true));
            string firstFailure = files.FirstOrDefault(f => f.State == "failed")?.Note ?? "";
            if (firstFailure.Length > 0) about.AddChild(Ui.Text(firstFailure, 13, dim: true));

            string path = folder.Path;
            if (failed + removed > 0)
            {
                Button again = Ui.Button("Try those again", "Forget which of this folder's files could not be read or were removed by you, so that they are read again", () =>
                {
                    if (_busy) return;
                    ModelLibrary.TryAgain(_state, _state.Folders.First(f => f.Path == path));
                    FoldersChanged?.Invoke();
                    ReadWanted?.Invoke();
                }, 140f);
                again.Disabled = _busy;
                row.AddChild(again);
            }
            Button remove = Ui.Button("Take off the list", "Stop reading this folder. Scans already read from it stay; remove those one by one from their Set up page", () => RemoveFolder(path), 150f);
            remove.Disabled = _busy;
            row.AddChild(remove);
            _rows.AddChild(card);
        }

        _log.Text = string.Join("\n", _state.Files.Where(f => f.Note.Length > 0).TakeLast(6).Select(f => f.Note));
    }
}

/// <summary>
/// Choosing which bone a scan is (page G4-uses, answer 7, D-267):
/// the whole skeleton to click its bone on (the wheel zooms, a drag turns),
/// or a search box over every bone and tooth. Chosen on the map, the side
/// comes from where one clicks, so a left bone is never filed as right by a
/// slip of the list. With no whole skeleton in the collection, the list alone.
/// </summary>
public partial class AssignWindow : Window
{
    /// <summary>The person chose a bone for the scan: (scan id, bone id).</summary>
    public event Action<string, string>? Assigned;

    private ContentPack? _pack;
    private string _scan = "";
    private Label _title = null!, _about = null!, _howTo = null!, _chosenName = null!, _chosenSide = null!, _pointed = null!, _note = null!;
    private LineEdit _filter = null!;
    private ItemList _bones = null!;
    private Button _assign = null!;
    private Control _mapColumn = null!;
    private readonly List<string> _shown = new();
    private string _chosen = "";
    private bool _chosenOnMap;

    /// <summary>The whole skeleton to click a bone on: its meshes are given by the window's owner, shared with the navigator's.</summary>
    public Bones.View.SkeletonFigure Figure { get; } = new() { Name = "AssignFigure" };
    /// <summary>What there is of a bone (a real scan lightest on the map, a generic model next), as the owner knows it.</summary>
    public Func<string, MapBoneLook> LookOf { get; set; } = _ => MapBoneLook.NoScan;
    /// <summary>The bone chosen, on the map or in the list; empty for none yet.</summary>
    public string Chosen => _chosen;
    /// <summary>The bone was chosen on the map, so its side came from where it was clicked.</summary>
    public bool ChosenOnMap => _chosenOnMap;
    /// <summary>The chosen card's line about the side, as shown.</summary>
    public string SideLine => _chosenSide.Text;
    /// <summary>The map is offered (the collection has a whole skeleton).</summary>
    public bool MapShown => _mapColumn.Visible;
    /// <summary>The window's first line: which scan is being assigned.</summary>
    public string Heading => _title.Text;

    public AssignWindow()
    {
        Title = "Which bone is this?";
        Size = new Vector2I(940, 680);
        Exclusive = true;
        Unresizable = false;
        Transient = true;
        Visible = false;
        CloseRequested += Hide;
    }

    public override void _Ready()
    {
        Panel backing = new();
        backing.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(backing);
        HBoxContainer row = new();
        row.AddThemeConstantOverride("separation", 18);
        AddChild(Ui.Padded(row));

        // The map, at the left.
        VBoxContainer mapColumn = new() { Name = "MapColumn", CustomMinimumSize = new Vector2(300f, 0f) };
        mapColumn.AddThemeConstantOverride("separation", 6);
        _mapColumn = mapColumn;
        Figure.CustomMinimumSize = new Vector2(300f, 480f);
        Figure.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        Figure.TooltipText = Bones.Ui.Tips.Text("The whole skeleton, a map and not bone. Click the bone this scan is: its side is where you click. The wheel zooms about the pointer, a drag turns it");
        Figure.ColourOf = MapColour;
        Figure.Clicked += bone => Choose(bone, onMap: true);
        Figure.Pointed += bone => _pointed.Text = bone.Length > 0 && _pack?.BoneById(bone) is { } pointed ? _pack.BoneDisplayName(pointed) : PointHint;
        mapColumn.AddChild(Figure);
        _pointed = Ui.Text(PointHint, 13, dim: true);
        mapColumn.AddChild(_pointed);
        row.AddChild(mapColumn);

        // The words, the search, what is chosen and the buttons, at the right.
        VBoxContainer column = new() { Name = "Words", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 10);
        row.AddChild(column);
        _title = Ui.Text("", 17);
        Bones.Ui.Look.MakeStrong(_title);
        column.AddChild(_title);
        _about = Ui.Text("", 14, dim: true);
        column.AddChild(_about);
        _howTo = Ui.Text("", 15);
        column.AddChild(_howTo);
        _filter = new LineEdit { PlaceholderText = "Type part of a bone's name", ClearButtonEnabled = true, TooltipText = Bones.Ui.Tips.Text("Shortens the list to bones whose name contains what you type") };
        _filter.TextChanged += _ => FillBones();
        column.AddChild(_filter);
        _bones = new ItemList { SizeFlagsVertical = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0f, 160f), TooltipText = Bones.Ui.Tips.Text("Every bone and tooth. Left and right are separate entries") };
        Bones.Ui.Look.FontSize(_bones, 16);
        _bones.ItemSelected += at => Choose(_shown[(int)at], onMap: false);
        _bones.ItemActivated += _ => AssignChosen();
        column.AddChild(_bones);

        PanelContainer card = new() { Name = "ChosenCard" };
        card.AddThemeStyleboxOverride("panel", Bones.Ui.Look.Box(Bones.Ui.Look.Panel, 8, 12, Bones.Ui.Look.FieldLine));
        VBoxContainer cardRows = new();
        cardRows.AddThemeConstantOverride("separation", 4);
        card.AddChild(cardRows);
        Label heading = Ui.Text("CHOSEN", 12, dim: true);
        Bones.Ui.Look.MakeStrong(heading);
        cardRows.AddChild(heading);
        _chosenName = Ui.Text("", 16);
        Bones.Ui.Look.MakeStrong(_chosenName);
        cardRows.AddChild(_chosenName);
        _chosenSide = Ui.Text("", 14, dim: true);
        cardRows.AddChild(_chosenSide);
        column.AddChild(card);

        HBoxContainer buttons = new();
        buttons.AddThemeConstantOverride("separation", 10);
        column.AddChild(buttons);
        _assign = Ui.Button("Assign", "File the scan under the chosen bone", AssignChosen, 130f);
        buttons.AddChild(_assign);
        buttons.AddChild(Ui.Button("Cancel", "Leave the scan where it is", Hide, 110f));
        _note = Ui.Text("Unknown bones and To verify: the side comes from where you click, so a left one is never filed as right by a slip of the list.", 13, dim: true);
        column.AddChild(_note);
        ShowChosen();
    }

    private const string PointHint = "Point at a bone to name it.";

    /// <summary>Ask which bone a scan is, starting the search from what its name suggested.</summary>
    public void Open(ContentPack pack, Specimen scan, string search, string title = "")
    {
        _pack = pack;
        _scan = scan.Id;
        bool map = pack.Skeleton != null;
        Bone? now = pack.BoneById(scan.Bone);
        string named = title.Length > 0 ? title : scan.Provenance.Source.Length > 0 ? scan.Provenance.Source : scan.Id;
        _title.Text = $"Assign \u201c{named}\u201d to a bone";
        _about.Text = (scan.Provenance.Source.Length > 0 && !scan.Provenance.Source.Contains(named, StringComparison.Ordinal) ? scan.Provenance.Source + "\n" : "")
            + $"Now filed under: {(now == null || now.Id == ContentPack.UnknownBoneId ? "Unknown bones" : pack.BoneDisplayName(now))}.";
        _howTo.Text = map ? "Click its bone on the map (the wheel zooms, a drag turns); or type to find it." : "Type part of its bone's name, and choose it in the list.";
        _mapColumn.Visible = map;
        _note.Visible = map;
        Size = map ? new Vector2I(940, 680) : new Vector2I(620, 640);
        _chosen = "";
        _chosenOnMap = false;
        _filter.Text = search;
        FillBones();
        ShowChosen();
        Figure.Reset();
        Figure.SetHover("");
        Figure.Recolour();
        if (IsInsideTree()) PopupCentered();
    }

    private void FillBones()
    {
        _bones.Clear();
        _shown.Clear();
        if (_pack == null) return;
        string wanted = _filter.Text.Trim();
        foreach (Bone bone in _pack.Bones)
        {
            string name = _pack.BoneDisplayName(bone);
            if (wanted.Length > 0 && !name.Contains(wanted, StringComparison.OrdinalIgnoreCase) && !bone.Latin.Contains(wanted, StringComparison.OrdinalIgnoreCase)) continue;
            _bones.AddItem(name);
            _shown.Add(bone.Id);
        }
        // The bone chosen stays chosen, and lit in the list while it is listed.
        if (_shown.IndexOf(_chosen) is int at and >= 0) _bones.Select(at);
    }

    /// <summary>The bones listed for the search as it stands.</summary>
    public IReadOnlyList<string> Listed => _shown;
    public string Search { get => _filter.Text; set { _filter.Text = value; FillBones(); } }

    /// <summary>Choose a bone: on the map (its side is where it was clicked) or in the list. It is lit on the map and in the list, and named in the chosen card.</summary>
    public void Choose(string boneId, bool onMap)
    {
        if (_pack?.BoneById(boneId) == null) return;
        string was = _chosen;
        _chosen = boneId;
        _chosenOnMap = onMap;
        int at = _shown.IndexOf(boneId);
        if (at >= 0)
        {
            if (!_bones.IsSelected(at)) _bones.Select(at);
            _bones.EnsureCurrentIsVisible();
        }
        else _bones.DeselectAll();
        ShowChosen();
        Figure.Recolour(was, boneId);
    }

    /// <summary>Choose a bone in the list and assign the scan to it, as selecting it and pressing Assign does.</summary>
    public bool Choose(string boneId)
    {
        int at = _shown.IndexOf(boneId);
        if (at < 0) return false;
        _bones.Select(at);
        Choose(boneId, onMap: false);
        AssignChosen();
        return true;
    }

    private void ShowChosen()
    {
        Bone? bone = _pack?.BoneById(_chosen);
        _assign.Disabled = bone == null;
        _chosenName.Text = bone == null ? "Nothing chosen yet" : _pack!.BoneDisplayName(bone);
        string side = bone == null ? "" : bone.Side switch { Bones.Core.Side.Left => "left", Bones.Core.Side.Right => "right", _ => "none (a bone of the midline)" };
        _chosenSide.Text = bone == null ? (MapShown ? "Click a bone on the map, or choose one in the list." : "Choose one in the list.")
            : _chosenOnMap ? "side from the map: " + side : "side from the list: " + side;
    }

    /// <summary>A bone's colour on the map: the one chosen lit, the one pointed at faintly; else as the whole skeleton shows what there is of it.</summary>
    private Color MapColour(string bone) =>
        bone == _chosen ? Bones.View.SkeletonLook.Teal
        : bone == Figure.Hover ? Bones.View.SkeletonLook.HoverTint
        : Bones.View.SkeletonLook.Of(LookOf(bone));

    /// <summary>File the scan under the bone chosen (Assign).</summary>
    public void AssignChosen()
    {
        if (_chosen.Length == 0 || _scan.Length == 0) return;
        string bone = _chosen;
        Hide();
        Assigned?.Invoke(_scan, bone);
    }
}

/// <summary>
/// Sources and licences: every scan in the collection with links to
/// the page it came from and to its licence, the sources themselves as
/// places to find more, and the person's own scans listed apart.
/// </summary>
public partial class SourcesWindow : Window
{
    /// <summary>Opens a web address. Replaced in test runs, which must not open a browser.</summary>
    public Action<string> OpenLink { get; set; } = address => OS.ShellOpen(address);

    private VBoxContainer _rows = null!;
    private ScrollContainer _scroll = null!;
    private readonly List<string> _links = new();

    // ---- The sites under "Finding more scans" (D-091) ----
    /// <summary>True for someone building the collection: the sites they add or change go into the collection's list.</summary>
    public bool ForBuilders { get; set; }
    /// <summary>The collection's list of sites (the pack's sites.json); empty when there is none to keep.</summary>
    public string PackSitesFile { get; set; } = "";
    /// <summary>The person's own list of sites, with the collection's they have hidden; empty when it is not kept (test runs).</summary>
    public string OwnSitesFile { get; set; } = "";
    /// <summary>What went wrong last with the list of sites, in a sentence, or "".</summary>
    public string LastProblem { get; private set; } = "";
    /// <summary>Every site, as listed (hidden ones too).</summary>
    public IReadOnlyList<SiteRow> SiteRows => _siteRows;
    /// <summary>The menu of one site (its ⋯ and its right-click).</summary>
    public PopupMenu SiteMenu => _siteMenu;
    /// <summary>The window that adds a site or changes one.</summary>
    public SiteWindow SiteEditor => _siteWindow;
    /// <summary>The site whose menu was opened last, by its key.</summary>
    public string SiteMenuKey => _menuKey;

    private ContentPack? _pack;
    private SourceList _sources = new();
    private SiteFile _packSites = new(), _ownSites = new();
    private List<SiteRow> _siteRows = new();
    private bool _showHidden;
    private PopupMenu _siteMenu = null!;
    private SiteWindow _siteWindow = null!;
    private string _menuKey = "";
    private TextEdit? _notices;

    public const int SiteOpen = 0, SiteChange = 1, SiteHide = 2, SiteRemove = 3;

    public SourcesWindow()
    {
        Title = "Sources and licences";
        Size = new Vector2I(980, 700);
        MinSize = new Vector2I(720, 480);
        Exclusive = true;
        Unresizable = false;
        Transient = true;
        Visible = false;
        CloseRequested += Hide;
    }

    public override void _Ready()
    {
        Panel backing = new();
        backing.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(backing);
        VBoxContainer column = new();
        column.AddThemeConstantOverride("separation", 10);
        AddChild(Ui.Padded(column));
        _scroll = new ScrollContainer { Name = "Page", SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        column.AddChild(_scroll);
        _rows = new VBoxContainer { Name = "Rows", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _rows.AddThemeConstantOverride("separation", 8);
        _scroll.AddChild(_rows);
        HBoxContainer buttons = new() { Alignment = BoxContainer.AlignmentMode.End };
        column.AddChild(buttons);
        buttons.AddChild(Ui.Button("Close", "Close this window", Hide, 110f));

        _siteMenu = new PopupMenu { Name = "SiteMenu" };
        Bones.Ui.Look.FontSize(_siteMenu, 15);
        _siteMenu.IdPressed += id => SiteChosen((int)id);
        AddChild(_siteMenu);
        _siteWindow = new SiteWindow { Name = "SiteEditor" };
        AddChild(_siteWindow);
    }

    /// <summary>Where the type comes from, and its licence.</summary>
    public const string TypePage = "https://rsms.me/inter/", TypeLicencePage = "https://openfontlicense.org";

    /// <summary>Terminologia Anatomica 2: where it is published, and how FIPAT asks it to be cited.</summary>
    public const string Ta2Page = "https://fipat.library.dal.ca/TA2",
        Ta2Citation = "FIPAT. Terminologia Anatomica. 2nd ed. FIPAT.library.dal.ca. Federative International Programme for Anatomical Terminology, 2019.";

    /// <summary>The review scheduler's source and its licence, whose text is kept in the app.</summary>
    public const string FsrsPage = "https://github.com/open-spaced-repetition/py-fsrs", FsrsLicencePage = "https://opensource.org/license/mit",
        FsrsLicenceFile = "res://licences/fsrs-LICENSE.txt";

    /// <summary>Every web address the page links to, in order.</summary>
    public IReadOnlyList<string> Links => _links;
    public int RowCount => _rows?.GetChildCount() ?? 0;

    private LinkButton Link(string text, string address)
    {
        _links.Add(address);
        LinkButton link = new() { Text = text, TooltipText = Bones.Ui.Tips.Text(address), FocusMode = Control.FocusModeEnum.None, Underline = LinkButton.UnderlineMode.Always };
        Bones.Ui.Look.FontSize(link, 14);
        link.Pressed += () => OpenLink(address);
        return link;
    }

    /// <summary>The page's parts, by name: "collection", "more" (finding more scans), "own", "names" (the names of bones and landmarks), "skeleton" (the whole skeleton, when the collection has one), "review" (review spread over days), "type" and "engine".</summary>
    private readonly Dictionary<string, (Button Heading, VBoxContainer Body, string Title)> _sections = new();
    /// <summary>The parts folded away; kept while the app runs, so the page opens as it was left. The engine's notices, long, start folded.</summary>
    private readonly HashSet<string> _folded = new() { "engine" };

    /// <summary>
    /// Start one part of the page: a heading that folds the part away and
    /// brings it back when pressed, and the box its rows go into.
    /// </summary>
    private VBoxContainer Section(string key, string title)
    {
        Button heading = new()
        {
            Flat = true,
            Alignment = HorizontalAlignment.Left,
            FocusMode = Control.FocusModeEnum.None,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            TooltipText = Bones.Ui.Tips.Text("Press to fold this part of the page away, or to bring it back"),
        };
        Bones.Ui.Look.FontSize(heading, 19);
        heading.Pressed += () => SetFolded(key, !_folded.Contains(key));
        VBoxContainer body = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 8);
        _rows.AddChild(heading);
        _rows.AddChild(body);
        _sections[key] = (heading, body, title);
        ShowFold(key);
        return body;
    }

    private void ShowFold(string key)
    {
        if (!_sections.TryGetValue(key, out (Button Heading, VBoxContainer Body, string Title) part)) return;
        bool folded = _folded.Contains(key);
        part.Body.Visible = !folded;
        // A minus while the part is open (pressing takes it away), a plus while it is folded.
        part.Heading.Text = (folded ? "+   " : "\u2212   ") + part.Title;
    }

    /// <summary>Fold one part of the page away, or bring it back. False if the page has no such part now.</summary>
    public bool SetFolded(string key, bool folded)
    {
        if (!_sections.ContainsKey(key)) return false;
        if (folded) _folded.Add(key);
        else _folded.Remove(key);
        ShowFold(key);
        if (!folded && key == "engine") FillNotices();
        return true;
    }

    /// <summary>Open one part of the page and scroll it into view. False if the page has no such part now.</summary>
    public bool ShowPart(string key)
    {
        if (!SetFolded(key, false)) return false;
        ScrollToLater(_sections[key].Heading);
        return true;
    }

    /// <summary>Scroll a part's heading to the top of the page once the page has been laid out again.</summary>
    private async void ScrollToLater(Control heading)
    {
        if (!IsInsideTree()) return;
        for (int i = 0; i < 2; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (IsInstanceValid(heading)) _scroll.ScrollVertical = (int)heading.Position.Y;
    }

    /// <summary>True while a part of the page is on the page and folded away.</summary>
    public bool IsFolded(string key) => _sections.TryGetValue(key, out (Button Heading, VBoxContainer Body, string Title) part) && !part.Body.Visible;
    /// <summary>The words of one part of the page, its labels' text one after another; empty if the page has no such part now.</summary>
    public string TextOf(string key)
    {
        if (!_sections.TryGetValue(key, out (Button Heading, VBoxContainer Body, string Title) part)) return "";
        System.Text.StringBuilder words = new();
        foreach (Node node in part.Body.FindChildren("*", "Label", true, false))
            if (node is Label label) words.Append(label.Text).Append('\n');
        return words.ToString();
    }

    /// <summary>The heading of one part of the page, which folds it when pressed; null if the page has no such part now.</summary>
    public Button? HeadingOf(string key) => _sections.TryGetValue(key, out (Button Heading, VBoxContainer Body, string Title) part) ? part.Heading : null;

    /// <summary>Fill the page from the collection as it stands and show it.</summary>
    public void Open(ContentPack pack)
    {
        _pack = pack;
        _sources = SourceList.Of(pack);
        _packSites = SiteFile.Load(PackSitesFile, out string packProblem);
        _ownSites = SiteFile.Load(OwnSitesFile, out string ownProblem);
        foreach (string problem in new[] { packProblem, ownProblem }.Where(p => p.Length > 0)) GD.PrintErr("Sites: " + problem);
        LastProblem = "";
        _siteRows = SiteBook.Rows(_sources, _packSites, _ownSites);
        Fill();
        if (IsInsideTree()) PopupCentered();
    }

    /// <summary>Build the page again from what is known, keeping where it was scrolled to.</summary>
    private void Fill()
    {
        if (_pack == null || _rows == null) return;
        int scrolled = _scroll.ScrollVertical;
        foreach (Node child in _rows.GetChildren()) { _rows.RemoveChild(child); child.QueueFree(); }
        _links.Clear();
        _sections.Clear();
        _notices = null;
        SourceList list = _sources;

        VBoxContainer rows = Section("collection", $"Scans in the collection ({list.Scans.Count})");
        rows.AddChild(Ui.Text("Every scan that comes with the app is a scan of real bone, used under the licence shown. Each row links to the page the scan came from and to the text of its licence.", 14, dim: true));
        if (list.Scans.Count == 0) rows.AddChild(Ui.Text("The collection has no scans yet.", 15, dim: true));
        foreach (SourceEntry entry in list.Scans)
        {
            PanelContainer card = new();
            VBoxContainer about = new();
            card.AddChild(Ui.Padded(about, 10));
            about.AddChild(Ui.Text($"{entry.Bone}  ·  {entry.Source}", 16));
            if (entry.Credit.Length > 0) about.AddChild(Ui.Text(entry.Credit, 13, dim: true));
            if (entry.Method.Length > 0) about.AddChild(Ui.Text(entry.Method, 13, dim: true));
            HBoxContainer links = new();
            links.AddThemeConstantOverride("separation", 18);
            about.AddChild(links);
            if (entry.PageUrl.Length > 0) links.AddChild(Link("The scan's page", entry.PageUrl));
            else links.AddChild(Ui.Text("No page recorded", 14, dim: true));
            if (entry.LicenceUrl.Length > 0) links.AddChild(Link($"Licence: {entry.Licence}", entry.LicenceUrl));
            else links.AddChild(new Label { Text = $"Licence: {(entry.Licence.Length > 0 ? entry.Licence : "not recorded")}", ClipText = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
            rows.AddChild(card);
        }

        _rows.AddChild(new HSeparator());
        rows = Section("more", "Finding more scans");
        rows.AddChild(Ui.Text("The collection's scans came from the places below, and each has more. Look for scans of real bone (surface scan, CT or micro-CT), and read the licence "
            + "on the scan's page before you download: for your own study, a licence that allows personal use is enough. Download the file, put it in a folder, and add that folder under \"Model folders…\". "
            + (ForBuilders ? "Sites you add or change here go into the collection's list, for everyone who uses it." : "Sites you add are kept on this computer, for you; ⋯ beside a site changes, hides or removes it."), 14, dim: true));
        FillSites(rows);
        if (list.Own.Count > 0)
        {
            _rows.AddChild(new HSeparator());
            rows = Section("own", $"Your own scans ({list.Own.Count})");
            rows.AddChild(Ui.Text("Read from your model folders, for your own use. They are on this computer only and are not part of the collection. Keeping to each one's licence is up to you.", 14, dim: true));
            foreach (SourceEntry entry in list.Own) rows.AddChild(Ui.Text($"{entry.Bone}  ·  {entry.Source}", 14));
        }

        // The names of the bones and landmarks: Terminologia Anatomica's terms, which FIPAT puts in the public domain (D-240).
        _rows.AddChild(new HSeparator());
        rows = Section("names", "The names of bones and landmarks");
        rows.AddChild(Ui.Text("The names of the bones and of the landmarks on them, in Latin and in English, with their numbers, come from Terminologia Anatomica, "
            + "second edition (TA2), by FIPAT, the Federative International Programme for Anatomical Terminology. FIPAT states that its individual terms are in the "
            + "public domain. The app holds the terms alone: the publication itself is not part of it.", 14, dim: true));
        rows.AddChild(Ui.Text(Ta2Citation, 13, dim: true));
        HBoxContainer nameLinks = new();
        nameLinks.AddThemeConstantOverride("separation", 18);
        nameLinks.AddChild(Link("Terminologia Anatomica 2", Ta2Page));
        rows.AddChild(nameLinks);

        // The generic skeleton (D-263 to D-265): a reference model, not bone, credited as its CC BY licence asks, with the changes made to it.
        if (_pack?.Skeleton is { } skeleton)
        {
            _rows.AddChild(new HSeparator());
            rows = Section("skeleton", "The whole skeleton");
            rows.AddChild(Ui.Text("The collection carries a whole skeleton, to serve as a map of the skeleton and as the board of its puzzles. It is not made from bone: "
                + "it is a reference model, " + skeleton.Source + ". It is never listed, studied or measured as a scan. "
                + (skeleton.MissingBones.Any() ? $"It has no model of {skeleton.MissingBones.Count()} of the bones and teeth, which it lists as missing. " : ""), 14, dim: true));
            if (list.Generic.Count > 0)
                rows.AddChild(Ui.Text($"The collection also carries BodyParts3D's own model of each bone and tooth, one by one ({list.Generic.Count}), as generic models: listed under their bones after "
                    + "the real scans, always called generic, and not scans of real bone. They come from the same reference model and are used under the same licence.", 14, dim: true));
            rows.AddChild(Ui.Text(skeleton.Credit + ".", 13, dim: true));
            rows.AddChild(Ui.Text("Changed for Bones: " + string.Join(" ", skeleton.Changes), 13, dim: true));
            HBoxContainer skeletonLinks = new();
            skeletonLinks.AddThemeConstantOverride("separation", 18);
            if (skeleton.SourcePage.Length > 0) skeletonLinks.AddChild(Link("BodyParts3D", skeleton.SourcePage));
            if (skeleton.LicencePage.Length > 0) skeletonLinks.AddChild(Link("Licence: " + skeleton.Licence, skeleton.LicencePage));
            rows.AddChild(skeletonLinks);
        }

        // The review schedule: a port of py-fsrs, whose MIT licence asks that its notice go with the app.
        _rows.AddChild(new HSeparator());
        rows = Section("review", "Review spread over days");
        rows.AddChild(Ui.Text("When study results are kept, the day each thing is asked again is worked out by FSRS, the Free Spaced Repetition Scheduler. "
            + "The app's scheduler is a port of py-fsrs by Open Spaced Repetition, used under the MIT licence; its text, below, comes with it.", 14, dim: true));
        HBoxContainer reviewLinks = new();
        reviewLinks.AddThemeConstantOverride("separation", 18);
        reviewLinks.AddChild(Link("py-fsrs's page", FsrsPage));
        reviewLinks.AddChild(Link("Licence: MIT", FsrsLicencePage));
        rows.AddChild(reviewLinks);
        string fsrsLicence = FileAccess.FileExists(FsrsLicenceFile) ? FileAccess.GetFileAsString(FsrsLicenceFile).Trim() : "";
        rows.AddChild(Ui.Text(fsrsLicence.Length > 0 ? fsrsLicence : "The licence's text is missing from this copy of the app.", 12, dim: true));

        // The type the window is set in, shipped with the app under its own licence.
        _rows.AddChild(new HSeparator());
        rows = Section("type", "The type the app uses");
        rows.AddChild(Ui.Text($"The window's words are set in {Bones.Ui.Look.TypeCredit}. That licence lets the type be shipped and used with the app; its text, below, comes with it.", 14, dim: true));
        HBoxContainer typeLinks = new();
        typeLinks.AddThemeConstantOverride("separation", 18);
        typeLinks.AddChild(Link("Inter's page", TypePage));
        typeLinks.AddChild(Link("Licence: SIL Open Font Licence 1.1", TypeLicencePage));
        rows.AddChild(typeLinks);
        string licence = FileAccess.FileExists(Bones.Ui.Look.LicenceFile) ? FileAccess.GetFileAsString(Bones.Ui.Look.LicenceFile).Trim() : "";
        rows.AddChild(Ui.Text(licence.Length > 0 ? licence : "The licence's text is missing from this copy of the app.", 12, dim: true));

        // The engine, its libraries and .NET: their notices must travel with the app.
        _rows.AddChild(new HSeparator());
        rows = Section("engine", "The engine and its libraries");
        rows.AddChild(Ui.Text("The app is made with the Godot Engine and runs on .NET. Their licences, and those of the libraries inside them, ask that their notices go with the app: here they are in full.", 14, dim: true));
        _notices = new TextEdit
        {
            Name = "Notices",
            Editable = false,
            WrapMode = TextEdit.LineWrappingMode.Boundary,
            CustomMinimumSize = new Vector2(0, 420),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            TooltipText = Bones.Ui.Tips.Text("The licences and notices of the engine, its libraries and .NET, in full. Select text to copy it"),
        };
        Bones.Ui.Look.FontSize(_notices, 12);
        rows.AddChild(_notices);
        if (!_folded.Contains("engine")) FillNotices();
        ShowFold("engine");

        if (scrolled > 0) _scroll.SetDeferred(ScrollContainer.PropertyName.ScrollVertical, scrolled);
    }

    // ---- The notices of the engine, its libraries and .NET ----------------------------------

    /// <summary>Where the .NET runtime's licence and its third-party notices are kept in the app.</summary>
    public const string DotNetLicenceFile = "res://licences/dotnet-LICENSE.txt", DotNetNoticesFile = "res://licences/dotnet-THIRD-PARTY-NOTICES.txt";

    private static string? _noticesText;

    /// <summary>
    /// The notices that must travel with the app, as one text: the engine's
    /// own licence; each part inside it with its copyright and licence; the
    /// text of each of those licences; then .NET's licence and its
    /// third-party notices. Made once, from the engine's own records.
    /// </summary>
    public static string NoticesText()
    {
        if (_noticesText != null) return _noticesText;
        System.Text.StringBuilder text = new();
        void Heading(string words)
        {
            text.Append('\n').Append(words).Append('\n').Append(new string('=', words.Length)).Append("\n\n");
        }
        Heading("Godot Engine");
        text.Append(Engine.GetLicenseText().Trim()).Append("\n");
        Heading("Parts of the engine, with their copyright and licence");
        foreach (Godot.Collections.Dictionary component in Engine.GetCopyrightInfo())
        {
            text.Append(component["name"].AsString()).Append('\n');
            foreach (Godot.Collections.Dictionary part in component["parts"].AsGodotArray<Godot.Collections.Dictionary>())
            {
                foreach (string holder in part["copyright"].AsGodotArray<string>()) text.Append("  Copyright ").Append(holder).Append('\n');
                text.Append("  Licence: ").Append(part["license"].AsString()).Append('\n');
            }
            text.Append('\n');
        }
        Heading("The licences named above, in full");
        Godot.Collections.Dictionary licences = Engine.GetLicenseInfo();
        foreach (Variant name in licences.Keys)
        {
            text.Append("--- ").Append(name.AsString()).Append(" ---\n\n");
            text.Append(licences[name].AsString().Trim()).Append("\n\n");
        }
        Heading(".NET");
        foreach (string file in new[] { DotNetLicenceFile, DotNetNoticesFile })
            text.Append(FileAccess.FileExists(file) ? FileAccess.GetFileAsString(file).Replace("\r\n", "\n").Trim() : $"The file {file.Replace("res://", "")} is missing from this copy of the app.").Append("\n\n");
        return _noticesText = text.ToString().TrimStart('\n');
    }

    /// <summary>Put the notices in their box: done only when the part is opened, since the text is long.</summary>
    private void FillNotices()
    {
        if (_notices != null && _notices.Text.Length == 0) _notices.Text = NoticesText();
    }

    /// <summary>The notices as the page shows them now; empty while their part has not been opened.</summary>
    public string NoticesShown => _notices?.Text ?? "";

    // ---- The sites under "Finding more scans" (D-091) -------------------------------------

    /// <summary>Whether hidden sites are listed (dimmed, marked hidden).</summary>
    public bool ShowHiddenSites
    {
        get => _showHidden;
        set
        {
            _showHidden = value;
            Later(Fill);
        }
    }

    private void Later(Action action) => Callable.From(action).CallDeferred();

    private void FillSites(VBoxContainer rows)
    {
        List<SiteRow> shown = _siteRows.Where(r => _showHidden || !r.Hidden).ToList();
        if (shown.Count == 0) rows.AddChild(Ui.Text(_siteRows.Count == 0 ? "No sites are listed yet." : "Every site is hidden: tick \"Show hidden sites\" to see them.", 15, dim: true));
        foreach (SiteRow site in shown)
        {
            string key = site.Key;
            VBoxContainer block = new() { Name = "Site " + key.Replace('.', '_').Replace(':', '_'), MouseFilter = Control.MouseFilterEnum.Pass };
            block.AddThemeConstantOverride("separation", 2);
            HBoxContainer line = new() { MouseFilter = Control.MouseFilterEnum.Pass };
            line.AddThemeConstantOverride("separation", 10);
            LinkButton link = Link(site.Name, site.Address);
            if (site.Hidden) link.Modulate = new Color(1, 1, 1, 0.55f);
            line.AddChild(link);
            foreach (string tag in new[] { site.Own ? "yours" : "", site.Hidden ? "hidden" : "" }.Where(t => t.Length > 0))
            {
                Label label = new() { Text = tag, Modulate = new Color(1, 1, 1, 0.7f) };
                Bones.Ui.Look.FontSize(label, 13);
                line.AddChild(label);
            }
            line.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Pass });
            Button more = new()
            {
                Name = "SiteMore",
                Text = "\u22ef",
                Flat = true,
                FocusMode = Control.FocusModeEnum.None,
                CustomMinimumSize = new Vector2(36, 30),
                TooltipText = Bones.Ui.Tips.Text("What can be done with this site: open it, change it, hide it or remove it. A right-click on the site does the same"),
            };
            Bones.Ui.Look.FontSize(more, 16);
            more.Pressed += () => OpenSiteMenu(key, more.GetScreenPosition() + new Vector2(0, more.Size.Y));
            line.AddChild(more);
            block.AddChild(line);
            if (site.About.Length > 0) block.AddChild(Ui.Text(site.About, 13, dim: true));
            if (site.FromScans) block.AddChild(Ui.Text($"{site.Scans} scan{(site.Scans == 1 ? "" : "s")} in the collection came from here: {string.Join("; ", site.Authors)}", 13, dim: true));
            foreach (Control target in new Control[] { block, line, link })
                target.GuiInput += input =>
                {
                    if (input is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } click)
                    {
                        OpenSiteMenu(key, target.GetScreenPosition() + click.Position);
                        target.AcceptEvent();
                    }
                };
            rows.AddChild(block);
        }

        HBoxContainer foot = new() { Name = "SiteButtons" };
        foot.AddThemeConstantOverride("separation", 14);
        foot.AddChild(Ui.Button("Add a site…", ForBuilders ? "Add a website to the collection's list, for everyone who uses the collection" : "Add a website to your own list, kept on this computer", AskForNewSite, 150f));
        int hidden = _siteRows.Count(r => r.Hidden);
        if (hidden > 0)
        {
            CheckBox showHidden = new()
            {
                Name = "ShowHiddenSites",
                Text = $"Show hidden sites ({hidden})",
                ButtonPressed = _showHidden,
                FocusMode = Control.FocusModeEnum.None,
                TooltipText = Bones.Ui.Tips.Text("List the collection's sites you have hidden, so that one can be shown again"),
            };
            Bones.Ui.Look.FontSize(showHidden, 14);
            showHidden.Toggled += on => ShowHiddenSites = on;
            foot.AddChild(showHidden);
        }
        rows.AddChild(foot);
        if (LastProblem.Length > 0) rows.AddChild(Ui.Text(LastProblem, 14));
    }

    /// <summary>Open one site's menu at a place on the screen (its ⋯, or where it was right-clicked).</summary>
    public void OpenSiteMenu(string key, Vector2 at)
    {
        if (_siteRows.FirstOrDefault(r => r.Key == key) is not { } site) return;
        _menuKey = key;
        _siteMenu.Clear();
        void Line(int id, string text, string tip, string? why = null)
        {
            _siteMenu.AddItem(text, id);
            int index = _siteMenu.GetItemIndex(id);
            _siteMenu.SetItemDisabled(index, why != null);
            _siteMenu.SetItemTooltip(index, Bones.Ui.Tips.Text(why ?? tip));
        }
        Line(SiteOpen, "Open the site", "Open the site in your web browser");
        Line(SiteChange, "Change…", "Change the site's name, its address or what to look for there", SiteBook.CannotChange(site, ForBuilders));
        if (site.Shipped)
        {
            if (site.Hidden) Line(SiteHide, "Show it again", "List this site again on this computer");
            else Line(SiteHide, "Hide it", "Leave this site off the list on this computer. It stays in the collection; \"Show hidden sites\" brings it back");
        }
        Line(SiteRemove, "Remove", site.Own ? "Take this site off your own list" : "Take this site off the collection's list, for everyone who uses the collection", SiteBook.CannotRemove(site, ForBuilders));
        _siteMenu.ResetSize();
        if (IsInsideTree())
        {
            _siteMenu.Position = (Vector2I)at;
            _siteMenu.Popup();
        }
    }

    /// <summary>A line of a site's menu was chosen.</summary>
    public void SiteChosen(int id)
    {
        if (_siteRows.FirstOrDefault(r => r.Key == _menuKey) is not { } site) return;
        switch (id)
        {
            case SiteOpen:
                OpenLink(site.Address);
                break;
            case SiteChange:
                if (SiteBook.CannotChange(site, ForBuilders) != null) return;
                _siteWindow.Open("Change a site", new Site { Name = site.Name, Address = site.Address, About = site.About },
                    site.Own ? "On your own list, kept on this computer." : "In the collection's list: the change is for everyone who uses the collection."
                        + (site.FromScans ? " Scans in the collection came from this site, so its address stays on it." : ""),
                    typed => Apply(SiteBook.Change(_siteRows, site.Key, typed, ForBuilders, _packSites, _ownSites), packChanged: !site.Own, ownChanged: true));
                break;
            case SiteHide:
                Apply(SiteBook.Hide(_siteRows, site.Key, !site.Hidden, _ownSites), packChanged: false, ownChanged: true);
                break;
            case SiteRemove:
                Apply(SiteBook.Remove(_siteRows, site.Key, ForBuilders, _packSites, _ownSites), packChanged: !site.Own, ownChanged: site.Own);
                break;
        }
    }

    /// <summary>Open the window that adds a site.</summary>
    public void AskForNewSite()
    {
        _siteWindow.Open("Add a site", new Site(),
            ForBuilders ? "It goes into the collection's list, for everyone who uses the collection." : "It is kept on this computer, on your own list.",
            typed => Apply(SiteBook.Add(_siteRows, typed, ForBuilders, _packSites, _ownSites), packChanged: ForBuilders, ownChanged: !ForBuilders));
    }

    /// <summary>After a change to the lists: keep them, list the sites again and show the page again. Returns the problem, or "".</summary>
    private string Apply(string problem, bool packChanged, bool ownChanged)
    {
        if (problem.Length > 0) return problem;
        try
        {
            if (packChanged && ForBuilders) _packSites.Save(PackSitesFile);
            if (ownChanged) _ownSites.Save(OwnSitesFile);
            LastProblem = "";
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            LastProblem = "The list of sites could not be saved. " + e.Message;
        }
        _siteRows = SiteBook.Rows(_sources, _packSites, _ownSites);
        if (!_siteRows.Any(r => r.Hidden)) _showHidden = false;
        Later(Fill);
        return "";
    }
}
