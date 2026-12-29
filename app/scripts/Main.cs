// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bones.Core;
using Bones.Core.Import;
using Bones.Data;
using Bones.Import;
using Bones.View;
using Godot;

namespace Bones;

/// <summary>
/// The bone browser: a list of every bone and tooth in the content pack on the
/// left, and the chosen bone's scan, or its generic model where there is no
/// scan, in a free-rotating 3D view.
///
/// A bone with neither yet shows nothing in the view; the app never invents a
/// shape for it. Bones opens on the whole skeleton, a map of every bone (a
/// reference model, not bone), listed first in the bone list.
/// </summary>
public partial class Main : Node3D
{
    /// <summary>The bone list's first row: the whole skeleton, to come back to it at any time.</summary>
    private const string SkeletonEntry = "@skeleton";
    private const string SpecimenPrefix = "specimen:";

    private OrbitCameraRig _rig = null!;
    private ViewInput _input = null!;
    private DirectionalLight3D _keyLight = null!;
    private Godot.Environment _environment = null!;
    private Node3D? _subject;
    private string _subjectLabel = "";
    private float _subjectRadius = 1f;

    private ContentPack? _pack;
    private string _packDirectory = "";
    private ImportWizard? _wizard;
    private string _showAfterImport = "";
    private IReadOnlyList<PackIssue> _packIssues = System.Array.Empty<PackIssue>();

    private Tree _tree = null!;
    private Label _panelTitle = null!;
    private Label _statusLabel = null!;
    private Label _titleLabel = null!;
    /// <summary>⋯ Model on the scan's title line: the model's menu (M13).</summary>
    private Button? _modelMenuButton;
    /// <summary>Whether the details under the name of what is on show are displayed. Set from the View menu.</summary>
    private bool _detailsShown = true;
    private Control _viewArea = null!;
    /// <summary>The middle of the window (the scan's name, the view, the lines under it): hidden while a study session is planned over the window.</summary>
    private Control _centreColumn = null!;
    private Bones.Ui.SidePanel _leftDock = null!, _rightDock = null!;
    private Bones.Ui.Foldable _helpFold = null!, _lightFold = null!;
    /// <summary>The arrow before the scan's name that collapses and expands the details under it.</summary>
    private Button _detailsArrow = null!;
    private Label _fpsLabel = null!;
    private StandardMaterial3D _highlight = null!;
    private MeshInstance3D? _selected;
    private readonly List<MeshInstance3D> _meshes = new();

    /// <summary>
    /// The person's data used to be kept in the engine's default folder
    /// for the project; the app now has a folder of its own. On the first
    /// start with the new folder, the data is moved across, before
    /// anything reads it. Test runs leave both folders alone.
    /// </summary>
    private static void MoveOldUserData()
    {
        if (!LayoutIsKept) return;
        string engineFolder = OS.GetName() == "Windows" || OS.GetName() == "macOS" ? "Godot" : "godot";
        string name = ProjectSettings.GetSetting("application/config/name", "Bones").AsString();
        string old = Path.Combine(OS.GetDataDir(), engineFolder, "app_userdata", name);
        (List<string> moved, List<string> problems) = UserDataMove.Run(old, OS.GetUserDataDir());
        if (moved.Count > 0) GD.Print($"Your layout, bookmarks, notes and own scans were moved from {old} to {OS.GetUserDataDir()}: {string.Join(", ", moved)}.");
        foreach (string problem in problems) GD.PrintErr("Could not be moved from the old data folder: " + problem);
    }

    public override void _Ready()
    {
        MoveOldUserData();
        // How long each step of long work takes is logged on the person's computer (not in a test run).
        TimingLog.Folder = LayoutIsKept ? Path.Combine(OS.GetUserDataDir(), "logs") : "";
        _highlight = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(0.25f, 0.62f, 1f, 0.28f),
        };

        _rig = new OrbitCameraRig { Name = "CameraRig" };
        AddChild(_rig);

        BuildLighting();
        BuildInterface();

        _input = new ViewInput { Name = "ViewInput" };
        AddChild(_input);
        // A study question planned with a fixed view keeps the scan as it is shown until it is answered.
        _input.Orbit += by => { if (!StudyViewFixed) _rig.OrbitBy(by); };
        _input.Pan += by => { if (!StudyViewFixed) _rig.PanBy(by); };
        _input.Zoom += by => { if (!StudyViewFixed) _rig.ZoomBy(by); };
        _input.Roll += by => { if (!StudyViewFixed) _rig.RollBy(by); };
        _input.ResetView += () => _rig.ResetView();
        _input.Tap += OnTap;
        _input.DoubleTap += OnDoubleTap;
        _input.CentreWanted += () => _rig.CentreTheScan();
        WatchHandsOn();
        _input.Paint += OnBrush;
        _input.PaintEnd += () => { StudyStrokeEnded(); _modelPanel.StrokeEnded(); };
        _input.RightTap += OnRightTap;
        _input.BrushSize += OnBrushSize;
        _input.Hover += PointerOverView;
        _input.LightDrag += OnLightDrag;
        _input.BoxChanged += box => _zoomBand.Box = box;
        // One box, one zoom: the mode ends with the box, as it does on Escape.
        _input.BoxDrawn += box => { ZoomToBox(box); SetZoomBox(false); LessonSaw("zoomed to a box"); };
        _input.BoxCancelled += () => SetZoomBox(false);
        // The wheel zooms only over the model view: over the sections at the sides it scrolls their lists, or does nothing.
        _input.IsOutsideTheView = over => _leftDock.IsAncestorOf(over) || _rightDock.IsAncestorOf(over) || over == _leftDock || over == _rightDock || _bar.IsAncestorOf(over) || over == _bar
            // Over a view panel the wheel zooms the panel, never the main view behind it.
            || _viewPanelLayer.IsAncestorOf(over)
            // Over a lesson's card it does nothing.
            || _tutorialLayer?.IsAncestorOf(over) == true;

        LoadLibrary();
        LoadMarks();
        LoadEdits();
        LoadOwnFacts();
        // The self-test's older checks run on the collection's real scans alone; the generic models have checks of their own (D-300).
        _genericHiddenForChecks = OS.GetCmdlineUserArgs().Contains("--selftest");
        LoadPack();
        // The self-test, the help pictures and --show start from a plain test shape, as they always have; an ordinary start opens on the whole skeleton, below.
        if (!OrdinaryStart) ShowTestShape();
        LoadBookmarks();
        // Model folders are read again at each start, so that new files come in on their own.
        if (LayoutIsKept && _library.Folders.Count > 0) StartReadingFolders();

        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--selftest") >= 0)
            RunSelfTest();
        else if (OS.GetCmdlineUserArgs().Any(a => a.StartsWith("--helppictures=")))
            MakeHelpPictures();
        else if (OS.GetCmdlineUserArgs().Any(a => a.StartsWith("--show=")))
            ShowRequestedScans();
        else
        {
            StartOnWholeSkeleton();
            // The first time Bones is started on this computer: the tutorial, offered once.
            if (LayoutIsKept) Later(OfferTutorial);
        }
    }

    /// <summary>An ordinary start: not the self-test, the help pictures or --show.</summary>
    private static bool OrdinaryStart => !OS.GetCmdlineUserArgs().Any(a => a == "--selftest" || a.StartsWith("--helppictures=") || a.StartsWith("--show="));

    /// <summary>
    /// How Bones opens: every group of the bone list closed, and the whole
    /// skeleton on show with its row (the list's first) chosen. Preferences ›
    /// Opening scans can open the scan looked at last instead.
    /// </summary>
    private void StartOnWholeSkeleton()
    {
        CloseEveryListGroup();
        if (ShowLastScan()) return;
        if (_pack?.Skeleton == null)
        {
            ShowNothing("Choose a bone in the list to see its scan or its generic model.");
            return;
        }
        ShowWholeSkeleton();
        if (RowWith(SkeletonEntry) is { } row) SelectListRowQuietly(row, keepChoice: false);
    }

    /// <summary>Close every group of the bone list, and keep them closed as the list is filled again until they are opened.</summary>
    private void CloseEveryListGroup()
    {
        foreach (TreeItem row in RowsWithRows()) row.Collapsed = true;
        RememberOpenRows();
    }

    /// <summary>
    /// "-- --show=<scan id>" opens the app on that scan. Given several, and
    /// "--screenshots=<folder>", it saves a picture of each from a few sides
    /// and quits: a quick way to check how scans look after a lighting change.
    /// With "--picture=<file>" or "--sheet=<file>" it saves a picture of the
    /// view or the six-view sheet of each ({id} in the name) and quits.
    /// </summary>
    private async void ShowRequestedScans()
    {
        string[] ids = OS.GetCmdlineUserArgs().Where(a => a.StartsWith("--show=")).Select(a => a["--show=".Length..]).ToArray();
        if (ids.Length == 0) return;
        bool pictures = OS.GetCmdlineUserArgs().Any(a => a.StartsWith("--screenshots="));
        // "--picture=<file>" and "--sheet=<file>": a picture of the view and the six-view sheet (V-50, V-51), then quit.
        bool outputs = OS.GetCmdlineUserArgs().Any(a => a.StartsWith("--picture=") || a.StartsWith("--sheet="));
        UseDisplayFromCommandLine();
        foreach (string id in ids)
        {
            SelectInList(id);
            if (!pictures && !outputs) return;
            await ScanShown();
            if (_sectionFromCommandLine.Length > 0)
            {
                WantSection(_sectionFromCommandLine, null);
                for (int i = 0; i < 600 && _section == null; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (_sectionShapeFromCommandLine == "slab") SetSlab(true);
                else if (_sectionShapeFromCommandLine == "box") SetBox(true);
                for (int i = 0; i < 600 && _outlineDue; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                for (int i = 0; i < 5; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                // "--outline=<file>" saves the section's outline too, for looking at the drawing ({id} is the scan's id).
                if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--outline=")) is { } outlineFile) SaveSectionOutline(outlineFile["--outline=".Length..].Replace("{id}", id));
            }
            // "--display=curvature" or "thickness": the map is worked out first, and how long that took is said.
            if (_colourMap != ColourMap.None)
            {
                for (int i = 0; i < 60 * 300 && _mapDrawn == null && _mapProblem.Length == 0; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                for (int i = 0; i < 5; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                GD.Print(_mapDrawn is { } map ? $"{map.Kind} map of {id}: {map.Surface.PointCount} points, {(map.Kind == ColourMap.Curvature ? $"{_mapDetail} detail over {map.Radius:0.###} mm, " : "")}"
                        + $"{(map.FromStore ? "read from the computer" : "worked out")} in {map.Seconds:0.00} s; scale to {(map.Kind == ColourMap.Curvature ? 1 / map.Range : map.Range):0.###} mm; {map.Values.Count(v => !float.IsFinite(v))} points with no value"
                    : $"{_colourMap} map of {id}: not drawn ({_mapProblem})");
            }
            // "--display=magnifier": a point is being placed, with the pointer held on the bone a little off the middle of the view.
            if (_loupeFromCommandLine) HoldLoupeOnBone();
            if (outputs) await MakePicturesFromCommandLine(id);
            if (!pictures) continue;
            await Snapshot("show-" + id + "-start");
            _rig.OrbitBy(new Vector2(420f, 120f));
            for (int i = 0; i < 40; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await Snapshot("show-" + id + "-turned");
            _rig.ZoomBy(0.35f);
            for (int i = 0; i < 60; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await Snapshot("show-" + id + "-close");
        }
        GetTree().Quit();
    }

    /// <summary>Open on the scan last looked at, if it is still here and Preferences › Opening scans says so (VP-5). Otherwise Bones opens on the whole skeleton.</summary>
    private bool ShowLastScan() => LayoutIsKept && _openLastAtStart && ShowScanIfHere(_lastScan);

    private bool ShowScanIfHere(string scanId)
    {
        if (scanId.Length == 0 || _pack == null || _pack.Specimens.All(s => s.Id != scanId)) return false;
        SelectInList(scanId);
        return true;
    }

    public override void _Notification(int what)
    {
        // On the way out, features not yet written into their model file go in.
        if (what == NotificationWMCloseRequest && _embedAt >= 0 && _embedAutomatically) EmbedFeaturesNow();
        if (what == NotificationWMCloseRequest)
        {
            // A rock part way is put back first: the view is kept as the person left it.
            RockPutBack();
            RememberViewOnShow();
            // The view panels as they are left, for the next start (VP-4): their latest turns and zooms too.
            SaveLayout();
        }
        if (what == NotificationPredelete) _scanCache.Clear();
    }

    public override void _Process(double delta)
    {
        _fpsLabel.Text = $"{Engine.GetFramesPerSecond():0} fps";
        _gizmo.SetCamera(_rig.ViewBasis);
        // A turntable: one turn in twenty seconds unless the speed has been changed.
        PollSpin(delta);
        PollRock(delta);
        PollPartMove(delta);
        PollBalls(delta);
        PollKeys();
        PollScans();
        FollowMap();
        PollNavigator();
        PollFigures();
        // The click surface of a scan read in the background is built a little each frame.
        _subjectScan?.BuildSomePieces();
        PollSurface();
        PollAbout();
        PollChecklist();
        PollFacts();
        PollMeasurementTable();
        PollSection();
        PollBookmarkPicture();
        PollEmbed();
        PollSaved();
        PollLibrary();
        PollLoupe(delta);
        PollColourMap();
        PollPanelKey();
        PollPreferences();
        PollStudy();
        PollCover();
        PollAttachments();
        PollLearn();
        PollTour();
        PollMapPreparation();
        HoldBackgroundWhileHandsOn();
        PollTurningPoint();
        PollViewPanels();
        PollSideBySide();
        PollTutorial(delta);
        // The rulers keep to the edges of the open part of the window, where the model shows.
        _rulers.Visible = _rulerSettings.Rulers || _rulerSettings.Grid;
        if (_rulers.Visible)
        {
            _rulers.Position = _viewArea.GlobalPosition;
            _rulers.Size = _viewArea.Size;
        }
    }

    // ---- Content pack ------------------------------------------------------

    private void LoadPack(string? fromDirectory = null)
    {
        string directory = fromDirectory ?? Path.Combine(PackLocator.PacksDirectory(), "human-adult");
        _packDirectory = directory;
        LoadResult result = PackLoader.Load(directory);
        _pack = result.Pack;
        // The person's own scans, read from their model folders, are listed with the pack's.
        string store = OwnStore();
        if (_pack != null && store.Length > 0 && File.Exists(Path.Combine(store, SpecimenStore.FileName)))
        {
            try
            {
                _pack = _pack.WithOwnScans(store, SpecimenStore.Read(store));
            }
            catch (System.Exception e) when (e is IOException or System.Text.Json.JsonException or InvalidDataException)
            {
                GD.PrintErr("Your own scans could not be listed: " + e.Message);
            }
        }
        // The self-test's older checks were written for a collection of real scans only (D-300).
        if (_pack != null && _genericHiddenForChecks) _pack = _pack.WithoutGeneric();
        // The names the person has given bones are shown in place of the standard ones.
        ApplyOwnNames();
        _packIssues = result.Issues;
        // A warning (a scan that needs review, landmarks not marked yet) is a note for whoever prepares the collection, printed plainly;
        // only an error, which keeps part of the pack from loading, goes out as one. The notes are not printed while the help's
        // pictures are made: there they read as if something had gone wrong with a picture.
        bool picturing = OS.GetCmdlineUserArgs().Any(a => a.StartsWith("--helppictures="));
        foreach (PackIssue issue in result.Issues)
            if (issue.Severity == IssueSeverity.Error) GD.PrintErr("Content pack: " + issue);
            else if (!picturing) GD.Print("Content pack: " + issue);

        _guesses.Clear();
        if (_pack == null)
        {
            FillBoneList();
            SetSkeletonWords("scans missing: put the packs folder beside Bones.exe", "The scans were not found. They are a separate download, Bones-<version>-scans.zip:\nput its \"packs\" folder beside Bones.exe, then start Bones again.\nExpected at: " + directory);
            return;
        }

        int errors = result.Issues.Count(i => i.Severity == IssueSeverity.Error);
        int ownCount = _pack.OwnScans.Count();
        int scannedBones = _pack.BonesScannedInPack(), modelled = _pack.Bones.Count(b => _pack.SpecimensOf(b.Id).Any(s => s.Generic));
        string there = (scannedBones == 0 ? "" : $"Real scans of {scannedBones}") + (modelled == 0 ? "" : (scannedBones == 0 ? "" : ", and ") + $"BodyParts3D's generic models of {modelled}");
        SetSkeletonWords($"{_pack.BonesWithModel()} of {_pack.Bones.Count} bones" + (ownCount > 0 ? $"  ·  {ownCount} of your own" : "") + (errors > 0 ? $"  ·  {errors} problem(s)" : ""),
            _pack.Info.Title + (there.Length > 0 ? $"\n{there}, of the {_pack.Bones.Count} bones and teeth" : "") + (errors > 0 ? $"\n{errors} problem(s) in the pack; see the Output panel" : ""));

        // Every source of scans has a colour of its own from the moment its first scan arrives.
        if (_marks.EnsureSources(_pack.Specimens.Select(SourceOf))) SaveMarks();
        StudyScansChanged(packToo: true);
        FillBoneList();
        _bookmarksPanel?.Refresh();
    }

    private static string DescribeKind(Specimen specimen) => specimen.Generic ? "generic model, not bone" : specimen.Kind switch
    {
        SpecimenKind.Juvenile => $"juvenile, {specimen.Age}",
        SpecimenKind.Pathological => specimen.Condition,
        _ => "reference scan",
    };

    private void OnTreeItemSelected()
    {
        string id = _tree.GetSelected()?.GetMetadata(0).AsString() ?? "";
        // Several scans chosen together (D-105): a scan's or a bone's row chosen alone lets them go; a heading keeps them.
        ListSelectionMoved(id, byThePerson: !_selectingInList);
        // A row chosen by the app itself (to follow a bookmark, say) is shown by whoever chose it, once.
        if (_selectingInList) return;
        if (id == SkeletonEntry) ShowWholeSkeletonFromList();
        else if (id.StartsWith(SpecimenPrefix)) ShowSpecimen(id[SpecimenPrefix.Length..]);
        else if (id.Length > 0) ShowBone(id);
    }

    private void ShowBone(string boneId)
    {
        if (_pack?.BoneById(boneId) is not { } bone) return;
        Specimen? specimen = ScanShownFor(boneId);
        if (specimen == null)
        {
            string latin = bone.Latin.Length > 0 ? $"  ({bone.Latin})" : "";
            IReadOnlyList<Specimen> ignored = _pack.SpecimensOf(boneId);
            ShowNothing($"{_pack.BoneDisplayName(bone)}{latin}\n" + (ignored.Count == 0 ? "No scan or model yet."
                : $"Ignored: its {ModelWords.Of(ignored)}. Scans › Show ignored scans lists what is ignored."));
            return;
        }
        ShowSpecimen(specimen.Id);
    }

    // ---- Scans: read without holding up the window, and kept ready --------------------

    /// <summary>
    /// A scan whose file is at least this large is read on another thread
    /// while the window stays live; a smaller one is read on the spot, which
    /// takes no time worth showing. Started with "-- --read-scans-directly",
    /// the app reads every scan on the spot, as it did before: a way round
    /// should reading in the background ever misbehave on some computer.
    /// </summary>
    private long _backgroundLoadFrom = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--read-scans-directly") >= 0 ? long.MaxValue : 1024 * 1024;
    /// <summary>The scans looked at lately, kept ready so that coming back to one is immediate.</summary>
    private readonly ScanCache _scanCache = new();
    /// <summary>The file the scan on show was read from, when it is a scan.</summary>
    private ReadyScan? _subjectScan;
    private bool _selectingInList;

    private sealed class ScanLoad
    {
        public string SpecimenId = "", Path = "";
        public System.Threading.Tasks.Task<ReadyScan> Task = null!;
        /// <summary>Still the scan the person is waiting to see. When they have moved on, it is kept ready for later instead.</summary>
        public bool Wanted;
        public System.Action? Then;
    }

    private readonly List<ScanLoad> _scanLoads = new();

    /// <summary>True while the scan that was asked for is still being read.</summary>
    private bool ScanIsLoading => _scanLoads.Any(l => l.Wanted);

    private static string ScanFileOf(ContentPack pack, Specimen specimen) =>
        Path.Combine(pack.DirectoryOf(specimen), specimen.Meshes.Display.Length > 0 ? specimen.Meshes.Display : specimen.Meshes.Inspect);

    /// <summary>
    /// Show a scan. One looked at lately is shown at once; a large one that
    /// has to be read is read in the background and shown when ready.
    /// <paramref name="then"/> runs once it is on show.
    /// </summary>
    private void ShowSpecimen(string specimenId, System.Action? then = null)
    {
        if (_pack?.Specimens.FirstOrDefault(s => s.Id == specimenId) is not { } specimen) return;
        if (_pack.BoneById(specimen.Bone) is not { } bone) return;
        string path = ScanFileOf(_pack, specimen);

        // The view panels close when another scan opens (answer 2, D-221): closed now, so that a scan one of them
        // held to compare goes back among those kept ready first, and is found there if it is the one wanted (VP-3).
        if (_viewPanels.Count > 0 && PanelsKey() != specimenId) CloseEveryViewPanel();
        // Side by side ends when another scan opens in the view (page S6).
        if (_side != null && PanelsKey() != specimenId) EndSideBySide(refit: false);
        // A scan asked for while a study session is planned over the window: the planner gives way, so that the scan is seen.
        StudyScanAsked(specimenId);
        ClosePlan();

        // The scan on show is put away ready first; if it is the one wanted, it comes straight back out.
        ClearSubject();
        if (_scanCache.Take(path) is { } kept)
        {
            StopWaitingForScans();
            if (ShowReady(specimen, kept)) then?.Invoke();
            return;
        }

        ScanStamp stamp = ScanStamp.Of(path);
        if (stamp.Exists && stamp.Length >= _backgroundLoadFrom)
        {
            ShowNothing($"{ScanTitle(specimen)}\nReading the scan…");
            ScanLoad? load = _scanLoads.FirstOrDefault(l => l.Path == path);
            if (load == null) _scanLoads.Add(load = new ScanLoad { Path = path, Task = ScanLoader.Start(path) });
            load.SpecimenId = specimenId;
            load.Then = then;
            load.Wanted = true;
            return;
        }

        StopWaitingForScans();
        if (ShowReady(specimen, ScanLoader.Read(path))) then?.Invoke();
    }

    /// <summary>Put a scan that has been read on show, with its settings and features. Returns false if it could not be read.</summary>
    private bool ShowReady(Specimen specimen, ReadyScan ready)
    {
        if (_pack?.BoneById(specimen.Bone) is not { } bone)
        {
            _scanCache.Put(ready);
            return false;
        }
        if (ready.Root == null)
        {
            GD.PrintErr(ready.Problem);
            ShowNothing($"{ScanTitle(specimen)}\nThe scan could not be loaded. {ready.Problem}");
            return false;
        }

        // The title and the lines under it: as the collection gives them, or as the person has written them (R-20).
        ShowSubject(ready.Root, ScanLabel(specimen));
        _subjectScan = ready;
        ShowModelFor(specimen);
        RememberScanOfBone(specimen);
        UpdateStatus();
        return true;
    }

    /// <summary>Something else is being shown: a scan still being read is no longer waited for. It is kept ready for later all the same.</summary>
    private void StopWaitingForScans()
    {
        foreach (ScanLoad load in _scanLoads)
        {
            load.Wanted = false;
            load.Then = null;
        }
    }

    /// <summary>Scans that have finished being read are shown, if still wanted, or kept ready.</summary>
    private void PollScans()
    {
        for (int i = _scanLoads.Count - 1; i >= 0; i--)
        {
            ScanLoad load = _scanLoads[i];
            if (!load.Task.IsCompleted) continue;
            _scanLoads.RemoveAt(i);
            ReadyScan ready = load.Task.IsCompletedSuccessfully
                ? load.Task.Result
                : new ReadyScan { Path = load.Path, Problem = $"Could not read {load.Path}." };
            Specimen? specimen = load.Wanted ? _pack?.Specimens.FirstOrDefault(s => s.Id == load.SpecimenId) : null;
            if (specimen == null || _pack == null || ScanFileOf(_pack, specimen) != load.Path)
            {
                _scanCache.Put(ready);
                continue;
            }
            System.Action? then = load.Then;
            if (ShowReady(specimen, ready)) then?.Invoke();
        }
    }

    /// <summary>Wait until the scan asked for is on show and can be clicked all over (or has failed to load).</summary>
    private async System.Threading.Tasks.Task ScanShown()
    {
        for (int i = 0; i < 60 * 600 && (ScanIsLoading || _subjectScan is { Pieces.Count: > 0 }); i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        for (int i = 0; i < 2; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    // ---- Importing scans ---------------------------------------------------

    /// <summary>
    /// Adding scans is for the people building the content, not for students:
    /// the button shows when the app is run from the editor, or when it is
    /// started with "-- --author".
    /// </summary>
    private static bool AuthoringEnabled() =>
        OS.HasFeature("editor") || System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--author") >= 0;

    private void OpenImportWizard()
    {
        if (_pack == null || _wizard == null) return;
        if (_reading != null)
        {
            Notice("The model folders are being read. Import a scan once that has finished.");
            return;
        }
        string selected = _tree.GetSelected()?.GetMetadata(0).AsString() ?? "";
        if (selected.StartsWith(SpecimenPrefix))
            selected = _pack.Specimens.FirstOrDefault(s => s.Id == selected[SpecimenPrefix.Length..])?.Bone ?? "";

        // While the form is open the keys and pointer belong to it, not to the 3D view.
        SetZoomBox(false);
        _input.SetProcess(false);
        _input.SetProcessUnhandledInput(false);
        _wizard.Open(_pack, _packDirectory, selected);
    }

    private void OnScanImported(string specimenId)
    {
        LoadPack();
        if (_pack != null) _wizard?.UsePack(_pack);
        _showAfterImport = specimenId;
    }

    private void OnWizardClosed()
    {
        _input.SetProcess(true);
        _input.SetProcessUnhandledInput(true);
        if (_showAfterImport.Length == 0) return;
        string specimenId = _showAfterImport;
        _showAfterImport = "";
        SelectInList(specimenId);
    }

    /// <summary>Find a scan's row in the bone list, open the groups above it, and show it.</summary>
    private void SelectInList(string specimenId, System.Action? then = null)
    {
        Specimen? specimen = _pack?.Specimens.FirstOrDefault(s => s.Id == specimenId);
        if (specimen == null) return;

        TreeItem? Find(TreeItem? item, string wanted)
        {
            for (; item != null; item = item.GetNext())
            {
                if (item.GetMetadata(0).AsString() == wanted) return item;
                if (Find(item.GetFirstChild(), wanted) is { } below) return below;
            }
            return null;
        }
        TreeItem? first = _tree.GetRoot()?.GetFirstChild();
        TreeItem? row = Find(first, SpecimenPrefix + specimenId) ?? Find(first, specimen.Bone);
        if (row == null)
        {
            ShowSpecimen(specimenId, then);
            return;
        }
        for (TreeItem? parent = row.GetParent(); parent != null; parent = parent.GetParent()) parent.Collapsed = false;
        // Choosing the row would show the scan; it is shown once, below.
        _selectingInList = true;
        try { row.Select(0); }
        finally { _selectingInList = false; }
        _tree.ScrollToItem(row);
        ShowSpecimen(specimenId, then);
    }

    // ---- Subject -----------------------------------------------------------

    /// <summary>The bone list's whole-skeleton row was chosen: the whole skeleton, with nothing chosen on it.</summary>
    private void ShowWholeSkeletonFromList()
    {
        if (_mapOnShow) ChooseOnMap("");
        else ShowWholeSkeleton();
    }

    /// <summary>For the self-test, the help pictures and --show only: a plain ring to start from, a test shape and not a bone. It is never listed.</summary>
    private void ShowTestShape()
    {
        ShowSubject(
            new MeshInstance3D
            {
                Name = "Test shape",
                Mesh = new TorusMesh { InnerRadius = 0.45f, OuterRadius = 1f, Rings = 96, RingSegments = 48 },
                RotationDegrees = new Vector3(65f, 20f, 0f),
            },
            "Test shape (not a bone)");
    }

    private void ShowSubject(Node3D subject, string label)
    {
        StopWaitingForScans();
        ClearSubject();
        _subject = subject;
        AddChild(subject);
        CollectMeshes(subject, subject.HasMeta(MeshLoader.NoColourMark));

        Aabb bounds = MeasureBounds();
        _subjectRadius = Mathf.Max(bounds.Size.Length() * 0.5f, 0.0001f);
        ApplySurfaceMode();
        ApplyRelief();
        _rig.Frame(bounds);
        // Scans come in real units (millimetres), so sizes vary a lot. Scale the
        // shadow range and the contact shading to the bone on show.
        _keyLight.DirectionalShadowMaxDistance = _subjectRadius * 8f;
        ApplyReliefReach();

        _subjectLabel = label;
        // A test shape or the whole skeleton has no settings; a scan's are loaded by ShowSpecimen straight after.
        ShowModelFor(null);
        UpdateStatus();
    }

    private void ShowNothing(string label)
    {
        StopWaitingForScans();
        ClearSubject();
        _subjectLabel = label;
        ShowModelFor(null);
        UpdateStatus();
    }

    private void ClearSubject()
    {
        // A scan hidden for a study question with no scan goes away seen, so that it comes back seen (10e-1).
        ShowSessionSubjectAgain();
        // The whole skeleton leaving the view takes its bits with it (G4).
        LeaveMap();
        // How the scan being left was looked at, for opening it as it was left (R-50).
        if (_subject != null) RememberViewOnShow();
        // Features still waiting to be written into the model file of the scan being left go in now,
        // while its surface and its size are still the ones in hand.
        if (_embedAt >= 0 && _embedAutomatically && _subject != null) EmbedFeaturesNow(leaving: true);
        _embedAt = -1;
        _embedProblem = "";
        // A box asked for was for the scan that is leaving.
        if (_zoomBoxWanted) SetZoomBox(false);
        if (_selected != null) _selected.MaterialOverlay = null;
        _selected = null;
        // A section belongs to the scan it was laid through: it goes, and the scan is left as it came.
        LeaveSection();
        RemoveDrawnAids();
        _meshes.Clear();
        if (_subject != null)
        {
            RemoveChild(_subject);
            if (_subjectScan is { } scan && scan.Root == _subject)
            {
                // A scan is put away ready, with its surface if that was worked out, so that coming back to it is immediate.
                if (_surfaceFor == _subject && _surface != null) scan.Surface = _surface;
                _scanCache.Put(scan);
            }
            else
            {
                _subject.QueueFree();
            }
            _subject = null;
        }
        _subjectScan = null;
    }

    /// <summary>
    /// The plain tone for scans that carry no colour of their own (most CT and
    /// micro-CT scans). A mid-light warm grey, matt: light enough to read as bone,
    /// dark enough that the lights leave room for relief to show.
    /// </summary>
    private static StandardMaterial3D NeutralMaterial() => new()
    {
        AlbedoColor = new Color(0.60f, 0.585f, 0.55f),
        Roughness = 0.8f,
        MetallicSpecular = 0.3f,
    };

    private void CollectMeshes(Node node, bool noColour)
    {
        if (node is MeshInstance3D mesh && mesh.Mesh != null)
        {
            _meshes.Add(mesh);
            // A scan with no colour of its own is shown in a plain neutral tone.
            if (mesh.MaterialOverride == null && mesh.Mesh.GetSurfaceCount() > 0 && (noColour || mesh.GetActiveMaterial(0) == null))
                mesh.MaterialOverride = NeutralMaterial();
            // A scan that stores a colour at each point has that colour shown. The file
            // format carries the colours, but the engine does not use them unless told to.
            if (mesh.Mesh is ArrayMesh array)
            {
                for (int surface = 0; surface < array.GetSurfaceCount(); surface++)
                {
                    bool hasColours = (array.SurfaceGetFormat(surface) & Mesh.ArrayFormat.FormatColor) != 0;
                    if (hasColours && array.SurfaceGetMaterial(surface) is BaseMaterial3D { AlbedoTexture: null } material)
                        material.VertexColorUseAsAlbedo = true;
                }
            }
            // A collision shape that matches the surface exactly, so clicks land on the real geometry.
            // A scan read in the background, or one kept ready, already has it.
            if (!MeshLoader.HasSurfaceToClick(mesh)) mesh.CreateTrimeshCollision();
        }
        foreach (Node child in node.GetChildren())
        {
            if (child is not StaticBody3D) CollectMeshes(child, noColour);
        }
    }

    private Aabb MeasureBounds()
    {
        bool any = false;
        Aabb total = new();
        foreach (MeshInstance3D mesh in _meshes)
        {
            Aabb box = mesh.GlobalTransform * mesh.GetAabb();
            total = any ? total.Merge(box) : box;
            any = true;
        }
        return any ? total : new Aabb(new Vector3(-1f, -1f, -1f), new Vector3(2f, 2f, 2f));
    }

    // ---- Selection ---------------------------------------------------------

    private bool TryPick(Vector2 screenPosition, out Vector3 point, out MeshInstance3D? mesh)
    {
        point = Vector3.Zero;
        mesh = null;

        Godot.Collections.Dictionary hit = CastAtModel(screenPosition);
        if (hit.Count == 0) return false;

        point = hit["position"].AsVector3();
        mesh = (hit["collider"].AsGodotObject() as Node)?.GetParent() as MeshInstance3D;
        return true;
    }

    private void OnTap(Vector2 screenPosition)
    {
        // On the whole skeleton a click chooses a bone (G4).
        if (MapTap(screenPosition)) return;
        // While a study session is on, a click on the bone answers a find question and chooses nothing.
        if (StudyTap(screenPosition)) return;
        // While the spots of a section through three points are being picked, a tap picks one.
        if (PickingThreePoints)
        {
            ThreePointsTap(screenPosition);
            return;
        }
        // While a feature is being added, a tap on the model places it.
        if (_modelPanel.IsPicking)
        {
            if (TryPickSurface(screenPosition, out Vector3 point, out Vector3 normal)) _modelPanel.Picked(point, normal);
            return;
        }
        if (_modelPanel.IsPainting) return;
        // With the names covered, a click on a mark shows its name.
        if (CoverActive && FeatureAt(screenPosition) is { Length: > 0 } covered && CoverShow(covered)) return;
        TryPick(screenPosition, out _, out MeshInstance3D? mesh);
        Select(mesh);
    }

    private void OnDoubleTap(Vector2 screenPosition)
    {
        // On the whole skeleton a double-click opens the bone's scan (G4).
        if (MapDoubleTap(screenPosition)) return;
        // The second click of a double-click is a click like any other while the spots of a section are picked.
        if (PickingThreePoints)
        {
            ThreePointsTap(screenPosition);
            return;
        }
        // While a distance or polygon is being picked, a double-click places the last point and finishes.
        if (_modelPanel.IsPickingMany)
        {
            if (TryPickSurface(screenPosition, out Vector3 last, out Vector3 lastNormal)) _modelPanel.Picked(last, lastNormal);
            _modelPanel.FinishPicking();
            return;
        }
        // Anywhere else a double-click does nothing to the view (D-169): quick strokes of turning by hand often count as one,
        // and the model must not jump. Turning about a spot is chosen from the right-click menu.
    }

    private void Select(MeshInstance3D? mesh)
    {
        if (_selected != null) _selected.MaterialOverlay = null;
        _selected = mesh;
        if (_selected != null) _selected.MaterialOverlay = _section != null ? ClippedCopy(_highlight) : _highlight;
        UpdateStatus();
    }

    // ---- Scene dressing ----------------------------------------------------

    private void BuildLighting()
    {
        _environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = Bones.Ui.Look.ViewDark,
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.8f, 0.85f, 1f),
            AmbientLightEnergy = 0.18f,
            TonemapMode = Godot.Environment.ToneMapper.Filmic,
            SsaoEnabled = true,
        };
        AddChild(new WorldEnvironment { Name = "Environment", Environment = _environment });

        // The background of the 3D view is a canvas of its own, behind the model: the plain backdrop, and on it the grid.
        _environment.BackgroundMode = Godot.Environment.BGMode.Canvas;
        _environment.BackgroundCanvasMaxLayer = -1;
        CanvasLayer backdrop = new() { Name = "Backdrop", Layer = -1 };
        AddChild(backdrop);
        _grid = new Bones.View.ViewGrid { Name = "Grid" };
        _grid.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        backdrop.AddChild(_grid);

        // The key light rides with the camera at a raking angle, so surface relief
        // stays readable from every side.
        _keyLight = new DirectionalLight3D
        {
            Name = "KeyLight",
            RotationDegrees = new Vector3(-28f, 38f, 0f),
            LightEnergy = 0.85f,
            ShadowEnabled = true,
        };
        _rig.Camera.AddChild(_keyLight);
        _rig.Camera.AddChild(new DirectionalLight3D
        {
            Name = "FillLight",
            RotationDegrees = new Vector3(15f, -50f, 0f),
            LightEnergy = 0.15f,
            LightColor = new Color(0.75f, 0.85f, 1f),
        });
    }

    private void BuildInterface()
    {
        // The look (Studio dark, its type and the text size kept on this computer) goes on before any part is made.
        Bones.Ui.Look.Apply(GetTree().Root, KeptTextSize());
        GiveEveryTickItsLook();
        CanvasLayer layer = new() { Name = "Interface" };
        AddChild(layer);

        // Drawn over the model and under every section: the rulers and the features' names.
        _rulers = new Bones.View.Rulers { Name = "Rulers", Visible = false, Settings = _rulerSettings };
        _rulers.View = () => _subject == null ? null : (_rig.Camera, _rig.Pivot);
        layer.AddChild(_rulers);
        _grid.Source = _rulers;
        BuildViewMarks(layer);
        _labels = new Bones.Model.FeatureLabels { Name = "FeatureNames" };
        layer.AddChild(_labels);
        // The attachments on the bone and their names beside it (S7-attach), under the features' names.
        BuildAttachmentLayer(layer);
        layer.MoveChild(_attachmentNames, _labels.GetIndex());

        // The bar across the top of the window, then the panels and the view under it.
        VBoxContainer window = new() { Name = "Window", MouseFilter = Control.MouseFilterEnum.Ignore };
        window.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        window.AddThemeConstantOverride("separation", 0);
        layer.AddChild(window);
        window.AddChild(BuildBar());
        MarginContainer margin = new() { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        foreach (string side in new[] { "margin_left", "margin_right", "margin_bottom" })
            margin.AddThemeConstantOverride(side, 16);
        margin.AddThemeConstantOverride("margin_top", 10);
        window.AddChild(margin);

        HBoxContainer row = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 8);
        margin.AddChild(row);

        // ---- Left: the rail, and beside it one full panel at a time, Skeleton or Bookmarks (M12, D-185, D-188).
        _leftRail = new Bones.Ui.Rail();
        _leftRail.Add("Skeleton", Bones.Ui.RailIcon.List, "Skeleton (Alt+1): every bone and tooth by region, with their scans. Press it again to fold the panel to the rail");
        _leftRail.Add("Bookmarks", Bones.Ui.RailIcon.Ribbon, "Bookmarks (Alt+2): the views you kept, and the groups made for you. Press it again to fold the panel to the rail");
        _leftRail.Add("Study", Bones.Ui.RailIcon.Question, "Study (Alt+4): questions on the scans, on your terms, with what you miss coming back sooner. Press it again to fold the panel to the rail");
        _leftRail.Pressed += RailPressed;
        row.AddChild(_leftRail);
        VBoxContainer leftPages = new() { Name = "LeftPages" };
        leftPages.AddThemeConstantOverride("separation", 0);
        _leftDock = new Bones.Ui.SidePanel("Skeleton", onLeft: true, leftPages, 380f, rail: true) { Name = "BonesSection" };
        _leftDock.LayoutChanged += SaveLayout;
        _leftDock.MenuWanted += _ => OpenWindowMenu(GetViewport().GetMousePosition());
        _leftDock.MoreWanted += OpenLeftMenu;
        _leftDock.CollapsedChanged += ApplyLeftPage;
        row.AddChild(_leftDock);
        // The count of scanned bones sits beside the panel's title; the collection's name and any problem in its tooltip.
        _panelTitle = _leftDock.Subtitle;

        // The parts of the window that can be shown and hidden (the right-click on the view lists them).
        BuildViewParts();

        // The Skeleton panel: a box to find a bone, a row of filters, and every bone by region.
        VBoxContainer boneListColumn = new() { Name = "SkeletonPage", SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        boneListColumn.AddThemeConstantOverride("separation", 8);
        _skeletonPage = boneListColumn;
        _boneFind = new LineEdit
        {
            Name = "FindABone",
            PlaceholderText = "Find a bone",
            ClearButtonEnabled = true,
            TooltipText = Bones.Ui.Tips.Text("Type part of a bone's name, or an everyday name (collar bone, kneecap): the list keeps only the bones that match, their groups open. Escape or the cross empties it"),
        };
        Bones.Ui.Look.FontSize(_boneFind, 15);
        _boneFind.TextChanged += _ => FillBoneList();
        _boneFind.GuiInput += e =>
        {
            if (e is InputEventKey { Pressed: true, Keycode: Key.Escape } && _boneFind.Text.Length > 0)
            {
                _boneFind.Text = "";
                FillBoneList();
                _boneFind.AcceptEvent();
            }
        };
        // At the top: the whole skeleton as a navigator (G4, answers 1, 5 and 6, D-267).
        boneListColumn.AddChild(BuildNavigator());
        boneListColumn.AddChild(_boneFind);
        _boneFilters = new Bones.Ui.ChoiceRow { Name = "SkeletonFilters" };
        _boneFilters.Make(new[]
        {
            ("All", "Every bone and tooth"),
            ("With a model", "Only the bones with something to look at: a real scan or a generic model"),
            ("My scans", "Only the bones with a scan of your own, and your own scans whose bone is still to be settled"),
            ("To verify", "Only your own scans whose bone is still to be settled: those the app could not match to a bone, and those known to be one of a few bones but not which"),
        }, BoneFilterAll);
        _boneFilters.Chosen += _ => { FillBoneList(); SaveLayout(); };
        boneListColumn.AddChild(_boneFilters);

        // "Import a scan…" is on the bar's Scan menu, while building content (D-111); the list has no button for it.

        _tree = new Tree
        {
            HideRoot = true,
            // The second column is narrow: it holds a scan's rating.
            Columns = 2,
            SelectMode = Tree.SelectModeEnum.Row,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            ScrollHorizontalEnabled = false,
            TooltipText = Bones.Ui.Tips.Text("Every bone and tooth, by region. Choose one to see its scan, or its generic model where there is no scan; a bone with neither yet is dimmed. "
                        + "The bars of colour say where a scan is from and which of your colour codes it carries. Right-click a scan to manage it; with a scan chosen, keys 1 to 5 rate it and 0 takes the rating away. "
                        + "Ctrl+click scans to choose several, Shift+click to choose every scan between; a right-click on one of them rates, colours, ignores or removes them all (Escape lets them go). "
                        + "Click a region's name to open or close it (Alt+click: everything in it); right-click any row to open or close its group, everything in it, the other groups or every group. "
                        + "Keys: up and down move; Right opens a group or goes into it, Left closes it or goes up to its group, Shift with either does everything in it; Home and End"),
        };
        _tree.SetColumnExpand(0, true);
        _tree.SetColumnExpand(1, false);
        _tree.SetColumnCustomMinimumWidth(1, 78);
        Bones.Ui.Look.FontSize(_tree, 16);
        _tree.AddThemeConstantOverride("v_separation", 8);
        _tree.ItemSelected += OnTreeItemSelected;
        _tree.ItemCollapsed += OnListRowCollapsed;
        _tree.GuiInput += OnBoneListInput;
        _tree.CustomMinimumSize = new Vector2(0f, 120f);
        boneListColumn.AddChild(_tree);
        leftPages.AddChild(boneListColumn);
        leftPages.AddChild(BuildBookmarks());
        leftPages.AddChild(BuildStudyPanel());
        leftPages.AddChild(BuildPlanPage());
        leftPages.AddChild(BuildSessionPage());
        leftPages.AddChild(BuildSessionEndPage());
        leftPages.AddChild(BuildLearnPage());
        leftPages.AddChild(BuildPaperFirstPage());
        leftPages.AddChild(BuildPaperPage());
        leftPages.AddChild(BuildPaperSheetPage());

        // ---- Middle: the scan's name and details, the view, and the lines of help under it.
        VBoxContainer column = new()
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        row.AddChild(column);
        _centreColumn = column;

        // Text over the 3D view gets a dark backing, so it stays readable when a bone is behind it.
        PanelContainer topBacking = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
        topBacking.AddThemeStyleboxOverride("panel", Backing(Bones.Ui.Look.OverView, 10));
        column.AddChild(topBacking);
        VBoxContainer topColumn = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
        topBacking.AddChild(topColumn);
        HBoxContainer topRow = new() { Name = "TitleRow", MouseFilter = Control.MouseFilterEnum.Ignore };
        topRow.AddThemeConstantOverride("separation", 10);
        topColumn.AddChild(topRow);

        // The name of what is on show: always displayed, whatever else is folded away.
        _titleLabel = new Label
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        Bones.Ui.Look.FontSize(_titleLabel, 20);
        Bones.Ui.Look.MakeStrong(_titleLabel);
        _detailsArrow = new Button
        {
            Name = "DetailsArrow",
            Flat = true,
            FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = new Vector2(26f, 26f),
            SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
            Visible = false,
        };
        _detailsArrow.Pressed += () => { SetDetailsShown(!_detailsShown); AreaToggled(); };
        topRow.AddChild(_detailsArrow);
        topRow.AddChild(_titleLabel);
        // ✓ Saved, or ✗ Modified with its link to save now (MainSaved.cs).
        BuildSavedMark(topRow);
        BuildAuthorTag(topRow);
        // ⋯ Model: the model's menu, as a right-click on the view opens it (M13).
        _modelMenuButton = new Button
        {
            Name = "ModelMenuButton",
            Text = "⋯ Model",
            FocusMode = Control.FocusModeEnum.None,
            SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
            TooltipText = Bones.Ui.Tips.Text("The model's menu: marking and measuring the scan on show, moving round it, and the scan itself (its figures, rating, pictures, saving a copy). A right-click on the view, or a long press, opens the same"),
            Visible = false,
        };
        Bones.Ui.Look.FontSize(_modelMenuButton, 14);
        _modelMenuButton.Pressed += () => OpenModelMenu(_modelMenuButton.GetGlobalRect().Position + new Vector2(0f, _modelMenuButton.Size.Y + 2f));
        topRow.AddChild(_modelMenuButton);
        // The whole skeleton's tag, Colour ▾ and ⤡ Back to …: on the title line only while it is on show (G4, D-266, D-267).
        BuildMapTitleBits(topRow);

        _fpsLabel = new Label { Name = "FramesPerSecond", HorizontalAlignment = HorizontalAlignment.Right, TooltipText = Bones.Ui.Tips.Text("Pictures drawn per second"), MouseFilter = Control.MouseFilterEnum.Stop };
        Bones.Ui.Look.FontSize(_fpsLabel, 16);
        _fpsLabel.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
        topRow.AddChild(_fpsLabel);

        _statusLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        Bones.Ui.Look.FontSize(_statusLabel, 16);
        _statusLabel.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
        topColumn.AddChild(_statusLabel);

        // The open middle of the view, with the gyro ball in its top right corner.
        HBoxContainer middle = new()
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        column.AddChild(middle);
        _viewArea = middle;
        // Top left: the hint of a tool in use; under it, the section's controls and the scale bar.
        middle.AddChild(BuildViewTopLeft());
        middle.AddChild(BuildViewCorner());

        Label help = new()
        {
            Text = KeysAndMouse,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        help.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
        Bones.Ui.Look.FontSize(help, 14);
        help.MouseFilter = Control.MouseFilterEnum.Ignore;
        PanelContainer helpBacking = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
        helpBacking.AddThemeStyleboxOverride("panel", Backing(Bones.Ui.Look.OverView, 10));
        helpBacking.AddChild(help);
        helpBacking.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _helpFold = new Bones.Ui.Foldable("Help", helpBacking, beside: true) { Name = "Help" };
        _helpFold.Toggled += AreaToggled;
        column.AddChild(_helpFold);

        // The named views and the turn buttons are in the right edge's Turning part (B3).

        // ---- Far right: the right edge, "View and measurements" (M12, B3).
        BuildModelPanel(row);

        // View panels (P1): the scan again in panels of their own over the model view, under the magnifier and the windows.
        BuildViewPanels(layer);

        // The magnifier while placing points, over the view's own buttons and names.
        BuildLoupe(layer);

        // The import form sits above everything else, hidden until asked for.
        _wizard = new ImportWizard { Name = "ImportWizard" };
        layer.AddChild(_wizard);
        _wizard.Imported += OnScanImported;
        _wizard.Closed += OnWizardClosed;
        BuildLibraryWindows();
        BuildManageWindows();

        _interfaceBuilt = true;
        LoadLayout();
        LoadLastViews();
        FillMenus();
    }

    private void SetDetailsShown(bool shown)
    {
        _detailsShown = shown;
        bool any = _statusLabel.Text.Length > 0;
        _statusLabel.Visible = shown && any;
        // The arrow before the name is there only while there are details to collapse.
        _detailsArrow.Visible = any;
        _detailsArrow.Icon = Bones.Ui.Swatches.Arrow(open: shown);
        _detailsArrow.TooltipText = Bones.Ui.Tips.Text(shown
            ? "Collapse the details under the scan's name: kind of specimen, source, side and anything awaiting review. The name itself always stays. The bar's Display does the same"
            : "Expand the details under the scan's name: kind of specimen, source, side and anything awaiting review. The bar's Display does the same");
    }

    /// <summary>An area of the window was collapsed or expanded by its own heading: remember it, and bring the View menu's ticks into step.</summary>
    private void AreaToggled()
    {
        SaveLayout();
        RefreshViewTicks();
    }

    private static StyleBoxFlat Backing(Color colour, int margin)
    {
        StyleBoxFlat box = new() { BgColor = colour };
        box.SetCornerRadiusAll(8);
        box.SetContentMarginAll(margin);
        return box;
    }

    private static void AddButton(Container parent, string text, System.Action onPressed, string tip = "")
    {
        Button button = new()
        {
            Text = text,
            TooltipText = Bones.Ui.Tips.Text(tip),
            // Large enough for a fingertip, and never steals the arrow keys.
            CustomMinimumSize = new Vector2(96f, 52f),
            FocusMode = Control.FocusModeEnum.None,
        };
        Bones.Ui.Look.FontSize(button, 16);
        button.Pressed += onPressed;
        parent.AddChild(button);
    }

    private void UpdateStatus()
    {
        string selection = _selected != null ? $"\nSelected: {_selected.Name}" : "";
        // The first line is the name of what is on show; it has a place of its own that is never folded away.
        string[] parts = _subjectLabel.Split('\n', 2);
        if (StudyHidesScan && PaperOn && _session?.Current is { } station)
        {
            // An exam paper's station: the scan's name, source and side are hidden until the answer sheet.
            _titleLabel.Text = $"Station {System.Math.Max(1, station.Station)} of {_paperStationCount} · {(OnGenericModel(station) ? "A generic model, not bone: its name" : "The scan’s name, source")} and side are hidden until the answer sheet";
            if (_modelMenuButton != null) _modelMenuButton.Visible = _subject != null;
            _statusLabel.Text = "";
            SetDetailsShown(_detailsShown);
            return;
        }
        if (StudyHidesScan && _session is { } asking)
        {
            // A study question: the scan's name, source and details are hidden until it is answered.
            _titleLabel.Text = $"Question {System.Math.Min(asking.Index + 1, asking.Count)} of {asking.Count} · "
                + (asking.Current is { SpecimenId.Length: 0 } ? "No scan: the question names the bone"
                    : asking.Current is { Kind: Bones.Core.Study.QuestionKind.FindFeature } ? "Find it: click on the bone" + (OnGenericModel(asking.Current) ? " (a generic model)" : "")
                    : OnTheBone(asking.Current) ? SessionOnBoneTitle(asking.Current!) : SessionHiddenWords(asking.Current));
            if (_modelMenuButton != null) _modelMenuButton.Visible = _subject != null;
            _statusLabel.Text = "";
            SetDetailsShown(_detailsShown);
            return;
        }
        if (_session != null && SessionSideHiddenTitle() is { Length: > 0 } sideHidden)
        {
            // A bone put in position, its side asked next: the bone is named, its side and the details that tell it are not.
            _titleLabel.Text = sideHidden;
            if (_modelMenuButton != null) _modelMenuButton.Visible = _subject != null;
            _statusLabel.Text = "";
            SetDetailsShown(_detailsShown);
            return;
        }
        if (_session is { Current.SpecimenId.Length: 0 } && _sessionSubjectHidden)
        {
            // A study question with no scan, answered: the scan hidden for it is not named.
            _titleLabel.Text = "No scan: the question names the bone";
            if (_modelMenuButton != null) _modelMenuButton.Visible = false;
            _statusLabel.Text = "";
            SetDetailsShown(_detailsShown);
            return;
        }
        _titleLabel.Text = parts[0];
        // The whole skeleton is a map, not a scan: the model's menu is not offered on it (G4).
        if (_modelMenuButton != null) _modelMenuButton.Visible = _subject != null && !_mapOnShow;
        _statusLabel.Text = ((parts.Length > 1 ? parts[1] : "") + DescribeSide() + selection + ViewPanelLine()).Trim('\n');
        SetDetailsShown(_detailsShown);
    }

    // ---- Self-test ---------------------------------------------------------

    /// <summary>
    /// Run with "-- --selftest" to exercise the view logic without a person at
    /// the controls. Prints PASS or FAIL lines and quits.
    /// </summary>
    private async void RunSelfTest()
    {
        // The tests look at a scan straight after choosing it, so every scan is read on the spot here.
        // Reading in the background has tests of its own, which turn it on for themselves.
        _backgroundLoadFrom = long.MaxValue;
        // Made-up scans state no units, so every one would carry the scale warning and its mark on each figure.
        // The warning has tests of its own, which turn it on for themselves.
        _scaleWarnings = false;
        int failures = 0;
        void Check(string name, bool ok)
        {
            GD.Print($"{(ok ? "PASS" : "FAIL")}: {name}");
            if (!ok) failures++;
        }

        // Let physics register the collision shapes.
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);

        // "--selftest-only=model" runs one part on its own, for quick checks while that part is being worked on.
        string only = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--selftest-only="))?["--selftest-only=".Length..] ?? "";
        if (only.Length > 0)
        {
            if (only == "model")
            {
                await RunModelSelfTest(Check);
                CheckTooltips(Check, "after the model part");
            }
            else if (only == "import") await RunImportSelfTest(Check);
            else if (only == "library") await RunLibrarySelfTest(Check);
            // The whole skeleton in the main view (G4), on the collection as it is.
            else if (only == "map") await MapSelfTest(Check);
            // The view panels' checks alone, on the first scan of the pack (they also run in the model part).
            else if (only == "viewpanels") await ViewPanelsSelfTest(Check);
            // The study mode's checks alone, on the collection as it is (they also run in the model part, on its cut-down copy).
            else if (only == "study")
            {
                await StudySelfTest(Check);
                await SessionSelfTest(Check);
            }
            // The help window and F1, and the tutorial's lessons done from end to end, on the collection as it is.
            else if (only == "help") await HelpSelfTest(Check);
            else if (only == "tutorial") await TutorialSelfTest(Check);
            else Check($"--selftest-only: there is no part called '{only}' (model, import, library, map, viewpanels, study, help, tutorial)", false);
            GD.Print(failures == 0 ? "SELFTEST OK (one part only)" : $"SELFTEST FAILED ({failures})");
            GetTree().Quit(failures == 0 ? 0 : 1);
            return;
        }

        Vector2 centre = GetViewport().GetVisibleRect().Size * 0.5f;
        float startDistance = _rig.Distance;
        Vector3 startPosition = _rig.Camera.GlobalPosition;

        Check("camera starts outside the subject", startDistance > _subjectRadius);

        // The test ring has a hole in the middle, so probe a point on the ring itself.
        // For a loaded scan, probe the middle of its first mesh.
        Vector3 probe = _meshes[0].Mesh is TorusMesh
            ? _meshes[0].GlobalTransform * new Vector3(0.725f, 0f, 0f)
            : (_meshes[0].GlobalTransform * _meshes[0].GetAabb()).GetCenter();
        Vector2 onSubject = _rig.Camera.UnprojectPosition(probe);
        Check("pick hits the subject", TryPick(onSubject, out Vector3 hitPoint, out MeshInstance3D? hitMesh) && hitMesh != null);
        Check("pick misses empty space", !TryPick(new Vector2(2f, 2f), out _, out _));

        OnTap(onSubject);
        Check("tap selects", _selected != null && _selected.MaterialOverlay == _highlight);
        OnTap(new Vector2(2f, 2f));
        Check("tap on empty space clears the selection", _selected == null);

        _rig.OrbitBy(new Vector2(240f, 0f));
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Check("orbit moves the camera", _rig.Camera.GlobalPosition.DistanceTo(startPosition) > 0.1f * _subjectRadius);
        Check("orbit keeps the distance", Mathf.Abs(_rig.Camera.GlobalPosition.DistanceTo(_rig.Pivot) - _rig.Distance) < 0.001f);

        // A full loop over the top must not jam: pitch through 360 degrees in steps.
        float perStep = Mathf.Tau / _rig.OrbitSpeed / 36f;
        Vector3 before = _rig.Camera.GlobalBasis.Z;
        for (int i = 0; i < 36; i++) _rig.OrbitBy(new Vector2(0f, perStep));
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Check("pitching through a full turn returns to the same view", _rig.Camera.GlobalBasis.Z.DistanceTo(before) < 0.01f);

        _rig.ZoomBy(0.5f);
        for (int i = 0; i < 90; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Check("zoom halves the distance", Mathf.Abs(_rig.Distance - startDistance * 0.5f) < startDistance * 0.02f);

        for (int i = 0; i < 200; i++) _rig.ZoomBy(0.5f);
        for (int i = 0; i < 120; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Check("zoom stops before passing through the pivot", _rig.Distance > 0f && _rig.Camera.Near < _rig.Distance);

        _rig.ResetView(snap: true);
        _rig.SetPivot(hitPoint);
        for (int i = 0; i < 120; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Check("set pivot glides to the picked point", _rig.Pivot.DistanceTo(hitPoint) < 0.01f * _subjectRadius);

        _rig.ResetView(snap: true);
        _rig.LookFrom(Vector3.Up, Vector3.Forward);
        for (int i = 0; i < 120; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Vector3 offset = (_rig.Camera.GlobalPosition - _rig.Pivot).Normalized();
        Check("top view puts the camera above", offset.Dot(Vector3.Up) > 0.999f);

        // ---- Input mapping: feed raw events in, check the intents that come out.
        Vector2 orbit = Vector2.Zero, pan = Vector2.Zero;
        float zoom = 1f, roll = 0f;
        int taps = 0, doubleTaps = 0;
        ViewInput probeInput = new();
        AddChild(probeInput);
        probeInput.SetProcess(false);
        probeInput.SetProcessUnhandledInput(false);
        probeInput.Orbit += v => orbit += v;
        probeInput.Pan += v => pan += v;
        probeInput.Zoom += f => zoom *= f;
        probeInput.Roll += r => roll += r;
        probeInput.Tap += _ => taps++;
        probeInput.DoubleTap += _ => doubleTaps++;
        void Clear() { orbit = Vector2.Zero; pan = Vector2.Zero; zoom = 1f; roll = 0f; taps = 0; doubleTaps = 0; }
        void Send(InputEvent e) => probeInput._UnhandledInput(e);
        InputEventMouseButton Button(MouseButton index, bool pressed, bool doubleClick = false) =>
            new() { ButtonIndex = index, Pressed = pressed, DoubleClick = doubleClick, Position = centre };
        InputEventScreenTouch Finger(int index, Vector2 at, bool pressed) =>
            new() { Index = index, Position = at, Pressed = pressed };
        InputEventScreenDrag Slide(int index, Vector2 from, Vector2 to) =>
            new() { Index = index, Position = to, Relative = to - from };

        Send(Button(MouseButton.Left, true));
        Send(new InputEventMouseMotion { ButtonMask = MouseButtonMask.Left, Relative = new Vector2(30f, 0f) });
        Send(Button(MouseButton.Left, false));
        Check("mouse left-drag orbits and is not a click", orbit == new Vector2(30f, 0f) && taps == 0);

        Clear();
        Send(Button(MouseButton.Left, true));
        Send(Button(MouseButton.Left, false));
        Check("mouse click without movement is a tap", taps == 1 && orbit == Vector2.Zero);

        Clear();
        Send(Button(MouseButton.Left, true, doubleClick: true));
        Send(Button(MouseButton.Left, false));
        Check("mouse double-click sets the pivot and is not a tap", doubleTaps == 1 && taps == 0);

        Clear();
        Send(new InputEventMouseMotion { ButtonMask = MouseButtonMask.Right, Relative = new Vector2(0f, 12f) });
        Check("mouse right-drag pans", pan == new Vector2(0f, 12f) && orbit == Vector2.Zero);

        Clear();
        Send(Button(MouseButton.WheelUp, true));
        Check("mouse wheel up zooms in", zoom < 1f);

        Clear();
        Send(new InputEventMouseMotion { Device = (int)InputEvent.DeviceIdEmulation, ButtonMask = MouseButtonMask.Left, Relative = new Vector2(30f, 0f) });
        Check("pretend mouse events made from touch are ignored", orbit == Vector2.Zero);

        Clear();
        Vector2 a = new(500f, 400f), b = new(700f, 400f);
        Send(Finger(0, a, true));
        Send(Slide(0, a, a + new Vector2(40f, 10f)));
        Send(Finger(0, a + new Vector2(40f, 10f), false));
        Check("one finger drag orbits and is not a tap", orbit == new Vector2(40f, 10f) && taps == 0);

        Clear();
        Send(Finger(0, a, true));
        Send(Finger(0, a, false));
        Check("one finger tap is a tap", taps == 1);

        Clear();
        Send(Finger(0, a, true));
        Send(Finger(1, b, true));
        Send(Slide(1, b, new Vector2(800f, 400f)));
        Check("two finger spread zooms in", Mathf.IsEqualApprox(zoom, 200f / 300f));
        Check("two finger spread pans by the midpoint shift", pan == new Vector2(50f, 0f));
        Check("two finger spread does not roll", Mathf.Abs(roll) < 0.0001f);
        Send(Finger(1, new Vector2(800f, 400f), false));
        Send(Finger(0, a, false));
        Check("lifting after two fingers is not a tap", taps == 0);

        Clear();
        Send(Finger(0, a, true));
        Send(Finger(1, b, true));
        Send(Slide(1, b, new Vector2(500f, 600f)));
        Check("two finger twist rolls by a quarter turn", Mathf.Abs(Mathf.Abs(roll) - Mathf.Pi * 0.5f) < 0.001f);
        Send(Finger(1, new Vector2(500f, 600f), false));
        Send(Finger(0, a, false));
        probeInput.QueueFree();

        // ---- Content pack and bone list.
        Check("content pack loads", _pack != null);
        Check("content pack has no errors", _packIssues.All(i => i.Severity != IssueSeverity.Error));
        Check("pack lists 206 bones and 32 teeth",
            _pack != null && _pack.Bones.Count(b => b.Kind == BoneKind.Bone) == 206 && _pack.Bones.Count(b => b.Kind == BoneKind.Tooth) == 32);

        HashSet<string> listed = new();
        void Walk(TreeItem? item)
        {
            for (; item != null; item = item.GetNext())
            {
                string id = item.GetMetadata(0).AsString();
                // Bones and teeth only: the rows of regions, and of scans waiting to be assigned, are not bones.
                if (id.Length > 0 && !id.StartsWith("@") && !id.StartsWith(GroupPrefix) && !id.StartsWith(VerifyPrefix) && !id.StartsWith(SpecimenPrefix)) listed.Add(id);
                Walk(item.GetFirstChild());
            }
        }
        Walk(_tree.GetRoot()?.GetFirstChild());
        Check("the list shows every bone and tooth", listed.Count == 238);

        string unscanned = _pack?.Bones.FirstOrDefault(b => _pack.SpecimensOf(b.Id).Count == 0)?.Id ?? "";
        if (unscanned.Length > 0)
        {
            ShowBone(unscanned);
            Check("a bone with no scan or model shows nothing and says so", _subject == null && _statusLabel.Text.Contains("No scan or model yet"));
        }

        // ---- Loading a scan file from disk while running (a one-triangle test file).
        Node3D? loaded = MeshLoader.LoadGlb(ProjectSettings.GlobalizePath("res://selftest/triangle.glb"), out string loadProblem);
        Check("a .glb file loads from disk at run time" + (loadProblem.Length > 0 ? $" ({loadProblem})" : ""), loaded != null);
        if (loaded != null)
        {
            ShowSubject(loaded, "Self-test triangle");
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            Check("the loaded scan is framed and can be picked", _meshes.Count == 1
                && TryPick(_rig.Camera.UnprojectPosition((_meshes[0].GlobalTransform * _meshes[0].GetAabb()).GetCenter()), out _, out MeshInstance3D? loadedMesh)
                && loadedMesh == _meshes[0]);
        }
        foreach (Specimen specimen in _pack?.Specimens ?? System.Array.Empty<Specimen>())
        {
            ShowBone(specimen.Bone);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            bool shown = _subject != null && _meshes.Count > 0;
            bool picked = shown && TryPick(GetViewport().GetVisibleRect().Size * 0.5f, out _, out _);
            Check($"scan '{specimen.Id}' loads and is framed ({(shown ? _meshes.Sum(m => m.Mesh.GetFaces().Length / 3) : 0)} triangles, radius {_subjectRadius:0.0})", shown);
            GD.Print($"  note: centre-of-view pick on '{specimen.Id}': {(picked ? "hit" : "miss (the centre of the bounding box may be empty space)")}");
        }
        Check("a missing scan file is reported, not crashed on", MeshLoader.LoadGlb("/no/such/file.glb", out string missing) == null && missing.Length > 0);

        await RunImportSelfTest(Check);
        await RunModelSelfTest(Check);
        await RunLibrarySelfTest(Check);
        await MapSelfTest(Check);
        await HelpSelfTest(Check);
        await TutorialSelfTest(Check);
        CheckTooltips(Check, "after every part");

        ShowTestShape();

        GD.Print(failures == 0 ? "SELFTEST OK" : $"SELFTEST FAILED ({failures})");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }

    /// <summary>
    /// With "--screenshots=<folder>" on the command line, the self-test saves
    /// pictures of what is on screen at a few points, for checking the layout.
    /// </summary>
    private async System.Threading.Tasks.Task Snapshot(string name)
    {
        string folder = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--screenshots="))?["--screenshots=".Length..] ?? "";
        if (folder.Length == 0) return;
        for (int i = 0; i < 4; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        Directory.CreateDirectory(folder);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(folder, name + ".png"));
    }

    /// <summary>
    /// Imports made-up test shapes through the import form into a temporary
    /// copy of the pack's records. The real pack is never written to.
    /// </summary>
    private async System.Threading.Tasks.Task RunImportSelfTest(System.Action<string, bool> Check)
    {
        if (_pack == null || _wizard == null)
        {
            Check("the import form is available", false);
            return;
        }

        string realRecords = File.ReadAllText(Path.Combine(_packDirectory, "specimens.json"));
        ContentPack realPack = _pack;
        string project = Path.Combine(Path.GetTempPath(), "bones-selftest-" + System.Guid.NewGuid().ToString("N"));
        try
        {
            string packCopy = ImportFixtures.CopyPackRecords(realPack, project);
            ContentPack copy = PackLoader.Load(packCopy).Pack!;
            string box = ImportFixtures.WriteTexturedBox(Path.Combine(project, "downloads", "Self_Test", "test-box"), 5000, 2500);
            string pyramid = ImportFixtures.WriteColouredPyramid(Path.Combine(project, "downloads", "Self_Test", "pyramid"));

            async System.Threading.Tasks.Task WaitWhileBusy()
            {
                for (int i = 0; i < 60 * 60 * 10 && _wizard.IsBusy; i++)
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            int importedEvents = 0;
            void CountImport(string _) => importedEvents++;
            _wizard.Imported += CountImport;

            // ---- A textured box, in centimetres, with an oversized colour image.
            _wizard.Open(copy, packCopy);
            Check("import form: opens", _wizard.Visible);
            await Snapshot("wizard-1-empty");
            Check("import form: nothing can be imported before a file is chosen", !_wizard.StartImport());
            _wizard.ChooseScan(box);
            await WaitWhileBusy();
            Check("import form: reports what the scan file holds",
                _wizard.Facts is { Triangles: 12, HasTextureCoordinates: true } && _wizard.Facts.TexturePath.EndsWith("box.png"));
            Bones.Core.Import.ImportRequest fromCredits = _wizard.BuildRequest();
            Check("import form: fills in source, page address and licence from the credits file beside the scan",
                fromCredits.Source.Contains("Self Test") && fromCredits.PageUrl == "https://example.org/test-box"
                && fromCredits.Licence == "CC BY 4.0" && fromCredits.Attribution.StartsWith("\"Test box\""));
            Check("import form: still refuses while the bone and the confirmations are missing", !_wizard.StartImport());
            await Snapshot("wizard-1-file-chosen");
            _wizard.GoTo(1);
            await Snapshot("wizard-2-bone-empty");
            _wizard.GoTo(2);
            await Snapshot("wizard-3-source-from-credits");
            _wizard.GoTo(3);
            await Snapshot("wizard-4-check-with-problems");

            fromCredits.BoneId = "vomer";
            fromCredits.Method = "Laser scan";
            fromCredits.Units = "cm";
            fromCredits.RealBoneConfirmed = true;
            fromCredits.LicenceConfirmed = true;
            fromCredits.ReviewNote = "self-test";
            _wizard.Fill(fromCredits);
            Bones.Core.Import.ImportRequest roundTrip = _wizard.BuildRequest();
            Check("import form: answers put into the form come back out unchanged",
                roundTrip.BoneId == "vomer" && roundTrip.Method == "Laser scan" && roundTrip.Units == "cm"
                && roundTrip.RealBoneConfirmed && roundTrip.LicenceConfirmed && roundTrip.ReviewNote == "self-test");

            _wizard.GoTo(1);
            await Snapshot("wizard-2-bone-chosen");
            _wizard.GoTo(3);
            await Snapshot("wizard-4-check-ready");
            Check("import form: starts once everything is filled in", _wizard.StartImport());
            await WaitWhileBusy();
            await Snapshot("wizard-5-result");
            Bones.Core.Import.ImportOutcome? outcome = _wizard.LastOutcome;
            if (outcome is { Ok: false }) GD.Print("  " + outcome.Error);
            Check("import: the textured box imports", outcome is { Ok: true, SpecimenId: "vomer_self_test_test_box" } && importedEvents == 1);
            foreach (string line in outcome?.Summary ?? new List<string>()) GD.Print("  " + line);

            string boxGlb = Path.Combine(packCopy, "specimens", outcome?.SpecimenId ?? "", "display.glb");
            Node3D? boxScene = MeshLoader.LoadGlb(boxGlb, out string boxProblem);
            Check("import: the written pack file loads" + (boxProblem.Length > 0 ? $" ({boxProblem})" : ""), boxScene != null);
            if (boxScene != null)
            {
                ShowSubject(boxScene, "Self-test box");
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                MeshInstance3D boxMesh = _meshes[0];
                Aabb bounds = boxMesh.GlobalTransform * boxMesh.GetAabb();
                Check("import: 12 triangles, and 2 cm became 20 mm",
                    boxMesh.Mesh.GetFaces().Length / 3 == 12 && bounds.Size.IsEqualApprox(new Vector3(20f, 20f, 20f)));

                // Picking only sees the outward side of a triangle, so a hit on the near
                // face proves the triangles face outward after the round trip through the file.
                Vector3 centre = bounds.GetCenter();
                bool hit = TryPick(_rig.Camera.UnprojectPosition(centre), out Vector3 point, out _);
                float toHit = _rig.Camera.GlobalPosition.DistanceTo(point), toCentre = _rig.Camera.GlobalPosition.DistanceTo(centre);
                Check("import: the surface faces outward (a pick lands on the near side)", hit && toHit < toCentre - 5f);

                BaseMaterial3D? material = boxMesh.Mesh.SurfaceGetMaterial(0) as BaseMaterial3D;
                Check("import: the material is not metallic and carries the colour image",
                    material != null && material.Metallic == 0f && Mathf.IsEqualApprox(material.Roughness, 0.75f) && material.AlbedoTexture != null);
                Check("import: the oversized colour image was scaled to the 4096-pixel limit, keeping its shape",
                    material?.AlbedoTexture is { } texture && texture.GetWidth() == 4096 && texture.GetHeight() == 2048);

                // Texture placement: the blue quarter of the image is its top-left; corner "vt 0 1" must land there.
                Mesh.ArrayType uvSlot = Mesh.ArrayType.TexUV;
                Vector2[] uvs = boxMesh.Mesh.SurfaceGetArrays(0)[(int)uvSlot].AsVector2Array();
                Image? shown = material?.AlbedoTexture?.GetImage();
                if (shown != null && shown.IsCompressed()) shown.Decompress();
                bool blueAtTopLeft = shown != null && shown.GetPixel(10, 10).B > 0.7f && shown.GetPixel(shown.GetWidth() - 10, shown.GetHeight() - 10).B < 0.7f;
                Check("import: the colour image is the right way up", blueAtTopLeft && uvs.Any(uv => uv.IsEqualApprox(new Vector2(0f, 0f))) && uvs.Length > 0);
            }

            // ---- The licence gate, through the form.
            _wizard.Open(copy, packCopy);
            _wizard.ChooseScan(box);
            await WaitWhileBusy();
            fromCredits.Licence = "CC BY-NC 4.0";
            _wizard.Fill(fromCredits);
            Check("import form: a non-commercial licence cannot be imported", !_wizard.StartImport());
            _wizard.GoTo(2);
            await Snapshot("wizard-3-licence-refused");
            fromCredits.HasWrittenPermission = true;
            _wizard.Fill(fromCredits);
            Check("import form: the same licence is accepted once written permission is declared", _wizard.BuildRequest().HasWrittenPermission
                && Bones.Core.Import.ImportRules.Problems(_wizard.BuildRequest(), copy).Count == 0);

            // ---- A pyramid with a colour at each point.
            _wizard.Open(PackLoader.Load(packCopy).Pack!, packCopy);
            _wizard.ChooseScan(pyramid);
            await WaitWhileBusy();
            _wizard.Fill(new Bones.Core.Import.ImportRequest
            {
                BoneId = "hyoid", Kind = SpecimenKind.Pathological, Condition = "self-test condition", Source = "Self Test", Licence = "CC0",
                Attribution = "Self Test", Method = "micro-CT", Units = "mm", RealBoneConfirmed = true, LicenceConfirmed = true, Downloaded = "2026-11-28",
            });
            Check("import form: a scan with colour per point starts", _wizard.StartImport());
            await WaitWhileBusy();
            Bones.Core.Import.ImportOutcome? pyramidOutcome = _wizard.LastOutcome;
            if (pyramidOutcome is { Ok: false }) GD.Print("  " + pyramidOutcome.Error);
            Node3D? pyramidScene = pyramidOutcome is { Ok: true }
                ? MeshLoader.LoadGlb(Path.Combine(packCopy, "specimens", pyramidOutcome.SpecimenId, "display.glb"), out _) : null;
            Check("import: the coloured pyramid imports and loads", pyramidScene != null);
            if (pyramidScene != null)
            {
                ShowSubject(pyramidScene, "Self-test pyramid");
                Godot.Collections.Array arrays = _meshes[0].Mesh.SurfaceGetArrays(0);
                Color[] colours = arrays[(int)Mesh.ArrayType.Color].AsColorArray();
                BaseMaterial3D? material = _meshes[0].Mesh.SurfaceGetMaterial(0) as BaseMaterial3D;
                Check("import: colours per point survive and are used for the surface",
                    colours.Length == 4 && colours.Any(c => c.R > 0.99f && c.G < 0.01f && c.B < 0.01f)
                    && material != null && material.VertexColorUseAsAlbedo && material.Metallic == 0f);
            }
            Specimen? pyramidRecord = PackLoader.Load(packCopy).Pack!.Specimens.FirstOrDefault(s => s.Id == pyramidOutcome?.SpecimenId);
            Check("import: the record keeps the kind and condition entered",
                pyramidRecord is { Kind: SpecimenKind.Pathological, Condition: "self-test condition" });

            // ---- A dense ball: over the display limit, so it must be reduced, with the distance measured.
            string ball = ImportFixtures.WriteDenseBall(Path.Combine(project, "downloads", "Self_Test", "ball"), 550, 30f, out int ballTriangles);
            _wizard.Open(PackLoader.Load(packCopy).Pack!, packCopy);
            _wizard.ChooseScan(ball);
            await WaitWhileBusy();
            Check($"import form: reports the dense scan's size ({ballTriangles:N0} triangles)", _wizard.Facts?.Triangles == ballTriangles);
            _wizard.Fill(new Bones.Core.Import.ImportRequest
            {
                BoneId = "sternum", Source = "Self Test", Licence = "CC BY 4.0", Attribution = "Self Test", Method = "CT", Units = "mm",
                RealBoneConfirmed = true, LicenceConfirmed = true,
            });
            ulong started = Time.GetTicksMsec();
            Check("import form: the dense scan starts", _wizard.StartImport());
            await WaitWhileBusy();
            Bones.Core.Import.ImportOutcome? ballOutcome = _wizard.LastOutcome;
            if (ballOutcome is { Ok: false }) GD.Print("  " + ballOutcome.Error);
            foreach (string line in ballOutcome?.Summary ?? new List<string>()) GD.Print("  " + line);
            GD.Print($"  dense import took {(Time.GetTicksMsec() - started) / 1000.0:0.0} s");
            Node3D? ballScene = ballOutcome is { Ok: true }
                ? MeshLoader.LoadGlb(Path.Combine(packCopy, "specimens", ballOutcome.SpecimenId, "display.glb"), out _) : null;
            await Snapshot("wizard-5-result-dense");
            Check("import: the dense ball imports and loads", ballScene != null);
            if (ballScene != null)
            {
                ShowSubject(ballScene, "Self-test ball");
                int shownTriangles = _meshes[0].Mesh.GetFaces().Length / 3;
                Vector3[] vertices = _meshes[0].Mesh.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                float worst = vertices.Max(v => Mathf.Abs(v.Length() - 30f));
                Check($"import: reduced to the display limit ({shownTriangles:N0} triangles shown)",
                    shownTriangles <= Bones.Core.Import.ImportPipeline.DisplayTriangleBudget && shownTriangles > 200_000);
                Check($"import: every point kept is still exactly on the ball (furthest off by {worst:0.00000} mm)", worst < 0.0005f);
                Specimen? ballRecord = PackLoader.Load(packCopy).Pack!.Specimens.FirstOrDefault(s => s.Id == ballOutcome!.SpecimenId);
                Check("import: the record states both triangle counts and the measured distance",
                    ballRecord != null && ballRecord.Provenance.Resolution.StartsWith("source mesh 605,000 triangles; display mesh")
                    && ballRecord.Provenance.Notes.Contains("lies within") && ballRecord.Provenance.Notes.Contains("no point was moved"));
            }

            // ---- A strong reduction, to see how far the reducer strays when pushed hard.
            Bones.Core.Import.ScanMesh ballMesh = Bones.Core.Import.ScanReader.Read(ball);
            int[] few = new EngineImportServices().Reduce(ballMesh, 20_000);
            Bones.Core.Import.ScanMesh ballReduced = Bones.Core.Import.MeshOps.WithTriangles(ballMesh, few);
            (double largest, double median, int checkedPoints, _) = Bones.Core.Import.MeshOps.MeasureDeviation(ballMesh, ballReduced);
            Check($"reducer: 605,000 triangles down to {few.Length / 3:N0}; furthest {largest:0.0000} mm, typical {median:0.0000} mm over {checkedPoints:N0} points",
                few.Length / 3 <= 22_000 && few.Length / 3 > 5_000 && largest < 0.1);

            // ---- Starting from a page address: the record fills the form, the download is found,
            // filed under downloads/ and unpacked (a zip inside a zip), and the file is checked against the page.
            ImportFixtures.FakeWeb web = new();
            const string CcBy = "http://creativecommons.org/licenses/by/4.0/";
            string goodPage = ImportFixtures.AddModelPage(web, new string('a', 32), "human-test-bone", "Human Test Bone", "Self Tester",
                "Real human test bone. Scanned by the self-test.", "by", "Creative Commons Attribution", CcBy, 12, "anatomy", "einscan");
            string plasticPage = ImportFixtures.AddModelPage(web, new string('b', 32), "plastic-bone", "Plastic Bone", "Self Tester",
                "A vertebra. This scan was of a plastic model, not a real bone.", "by", "Creative Commons Attribution", CcBy, 12);
            string closedPage = ImportFixtures.AddModelPage(web, new string('c', 32), "closed-bone", "Closed Bone", "Self Tester",
                "Real human bone.", "by-nc-nd", "Creative Commons Attribution-NonCommercial-NoDerivs", "http://creativecommons.org/licenses/by-nc-nd/4.0/", 12);
            string otherPage = ImportFixtures.AddModelPage(web, new string('d', 32), "other-bone", "Other Bone", "Self Tester",
                "Real human bone.", "by", "Creative Commons Attribution", CcBy, 99);
            string browser = Path.Combine(project, "browser-downloads");
            string boxFolder = Path.GetDirectoryName(box)!;
            ImportFixtures.WriteDownload(browser, "human-test-bone", "Test Bone", new[] { box, Path.Combine(boxFolder, "box.mtl"), Path.Combine(boxFolder, "box.png") });
            ImportFixtures.WriteDownload(browser, "other-bone", "Other", new[] { pyramid });
            string downloadsRoot = Path.Combine(project, "downloads");

            void OpenWithWeb()
            {
                _wizard.Open(PackLoader.Load(packCopy).Pack!, packCopy);
                _wizard.WebForTesting = web;
                _wizard.BrowserDownloadsForTesting = browser;
            }

            OpenWithWeb();
            _wizard.LookUp(goodPage);
            await WaitWhileBusy();
            Bones.Core.Import.ImportRequest fromPage = _wizard.BuildRequest();
            Check("page look-up: title, author and licence are read from the site's record",
                _wizard.Record is { Title: "Human Test Bone", Author: "Self Tester", Licence: "CC BY 4.0", SaysReal: true });
            Check("page look-up: the form is filled in from the record, credit line and scanning method included",
                fromPage.Source == "Self Tester, \"Human Test Bone\"" && fromPage.PageUrl == goodPage && fromPage.Licence == "CC BY 4.0"
                && fromPage.Attribution.StartsWith("\"Human Test Bone\" (" + goodPage + ") by Self Tester is licensed under Creative Commons Attribution")
                && fromPage.Method == "Structured-light scan (named on the page: einscan)");
            await Snapshot("wizard-1-page-looked-up");

            Check("page look-up: the download is found where the browser saved it", _wizard.UseDownloadedArchive());
            await WaitWhileBusy();
            string filed = Path.Combine(downloadsRoot, "Self_Tester", "human-test-bone.zip");
            string unpacked = Path.Combine(downloadsRoot, "Self_Tester", "human-test-bone", "source", "Test Bone", "box.obj");
            Check("download: the archive is copied into the author's folder under downloads, and the browser's copy is left alone",
                File.Exists(filed) && File.Exists(Path.Combine(browser, "human-test-bone.zip")));
            Check("download: the zip inside the zip is unpacked, and the scan inside is the one used",
                File.Exists(unpacked) && _wizard.ScanFile == unpacked && _wizard.Facts is { Triangles: 12 });
            Check("download: the file is recognised as the one the page describes", _wizard.FileMatchesPage == true);
            await Snapshot("wizard-1-download-used");

            fromPage = _wizard.BuildRequest();
            fromPage.BoneId = "mandible";
            fromPage.Units = "cm";
            fromPage.RealBoneConfirmed = true;
            fromPage.LicenceConfirmed = true;
            _wizard.Fill(fromPage);
            _wizard.GoTo(3);
            await Snapshot("wizard-4-check-from-page");
            Check("page look-up: an import that started from a page address starts", _wizard.StartImport());
            await WaitWhileBusy();
            Bones.Core.Import.ImportOutcome? pageOutcome = _wizard.LastOutcome;
            if (pageOutcome is { Ok: false }) GD.Print("  " + pageOutcome.Error);
            Specimen? pageRecord = PackLoader.Load(packCopy).Pack!.Specimens.FirstOrDefault(s => s.Id == pageOutcome?.SpecimenId);
            Check("page look-up: the scan's record says it was checked against the page, and where the original is kept",
                pageOutcome is { Ok: true } && pageRecord != null
                && pageRecord.Provenance.Notes.Contains("Checked against Sketchfab's record for the page")
                && pageRecord.Provenance.Notes.Contains("downloads/Self_Tester/human-test-bone/source/Test Bone/box.obj")
                && pageRecord.Provenance.PageUrl == goodPage && pageRecord.Provenance.Licence == "CC BY 4.0");
            string creditsFile = Path.Combine(downloadsRoot, "Self_Tester", "credits.txt");
            Check("page look-up: the credit line is added to the author's credits file",
                File.Exists(creditsFile) && File.ReadAllText(creditsFile).Contains(goodPage) && pageOutcome!.Summary.Any(l => l.Contains("Credit line added")));
            await Snapshot("wizard-5-result-from-page");

            // A page that says the scan is of a plastic model: cannot be imported, whatever is ticked.
            OpenWithWeb();
            _wizard.LookUp(plasticPage);
            await WaitWhileBusy();
            _wizard.ChooseScan(box);
            await WaitWhileBusy();
            await Snapshot("wizard-1-page-not-real");
            fromPage = _wizard.BuildRequest();
            fromPage.BoneId = "mandible"; fromPage.Units = "cm"; fromPage.RealBoneConfirmed = true; fromPage.LicenceConfirmed = true;
            _wizard.Fill(fromPage);
            Check("page look-up: a page that says 'plastic model, not a real bone' blocks the import",
                _wizard.Record is { NotRealWording.Length: > 0 } && Bones.Core.Import.ImportRules.Problems(_wizard.BuildRequest(), copy).Count == 0 && !_wizard.StartImport());

            // A non-commercial, no-changes licence read from the page: refused.
            OpenWithWeb();
            _wizard.LookUp(closedPage);
            await WaitWhileBusy();
            _wizard.ChooseScan(box);
            await WaitWhileBusy();
            fromPage = _wizard.BuildRequest();
            fromPage.BoneId = "mandible"; fromPage.Units = "cm"; fromPage.RealBoneConfirmed = true; fromPage.LicenceConfirmed = true;
            _wizard.Fill(fromPage);
            Check("page look-up: a non-commercial, no-changes licence read from the page is refused",
                _wizard.BuildRequest().Licence == "CC BY-NC-ND 4.0" && !_wizard.StartImport());

            // A file that is not the one the page describes: flagged, and the record says so.
            OpenWithWeb();
            _wizard.LookUp(otherPage);
            await WaitWhileBusy();
            Check("download: a second model's archive is found by its own name", _wizard.UseDownloadedArchive());
            await WaitWhileBusy();
            Check("download: a file whose triangle count differs from the page is flagged", _wizard.FileMatchesPage == false && _wizard.Facts is { Triangles: 4 });
            await Snapshot("wizard-1-file-differs-from-page");

            // ---- What the page's title and tags say is filled in: the bone, the side, the kind of specimen.
            string sidedUid = new string('f', 32);
            string sidedPage = ImportFixtures.AddModelPage(web, sidedUid, "right-os-coxa-test", "Right Os Coxa", "Self Tester",
                "Real human os coxa from the self-test collection. Scanned for teaching.", "by", "Creative Commons Attribution", CcBy, 4, "anatomy", "pelvis", "artec");
            Image swatch = Image.CreateEmpty(448, 252, false, Image.Format.Rgb8);
            swatch.Fill(new Color(0.78f, 0.72f, 0.6f));
            web.Files[ImportFixtures.PictureAddress(sidedUid, 448)] = swatch.SavePngToBuffer();
            string femurPage = ImportFixtures.AddModelPage(web, new string('9', 32), "human-femur-test", "Human Femur", "Self Tester",
                "Real human femur.", "by", "Creative Commons Attribution", CcBy, 4, "femur", "anatomy");
            string fetalPage = ImportFixtures.AddModelPage(web, new string('8', 32), "fetal-test", "Human Fetal Mandible", "Self Tester",
                "Real human bone.", "by", "Creative Commons Attribution", CcBy, 4, "fetal");
            string eitherPage = ImportFixtures.AddModelPage(web, new string('7', 32), "either-test", "Human Cervical Vertebra (C3 or C4)", "Self Tester",
                "Real human bone.", "by", "Creative Commons Attribution", CcBy, 4);
            ImportFixtures.WriteDownload(browser, "right-os-coxa-test", "Os coxa", new[] { pyramid });

            OpenWithWeb();
            _wizard.LookUp(sidedPage);
            await WaitWhileBusy();
            for (int i = 0; i < 240 && !_wizard.ShowsPicture; i++) await Frames(1);
            Check("page look-up: 'Right Os Coxa' fills in the right hip bone, with nothing left for the anatomist to settle about the side",
                _wizard.Reading is { BoneId: "hip_bone_r", SideStated: true } && _wizard.BoneId == "hip_bone_r" && _wizard.BuildRequest().ReviewNote == "");
            Check("page look-up: the page's own picture of the model is shown", _wizard.ShowsPicture);
            await Snapshot("wizard-1-page-names-bone-and-side");
            Check("page look-up: the download for that page is found", _wizard.UseDownloadedArchive());
            await WaitWhileBusy();
            _wizard.GoTo(1);
            await Snapshot("wizard-2-bone-from-page");
            fromPage = _wizard.BuildRequest();
            Check("page look-up: with the bone, credit, licence and method read from the page, only the two confirmations are left to a person",
                fromPage.BoneId == "hip_bone_r" && fromPage.Method == "Structured-light scan (named on the page: artec)" && fromPage.Licence == "CC BY 4.0"
                && Bones.Core.Import.ImportRules.Problems(fromPage, copy).Count == 2 && !fromPage.RealBoneConfirmed && !fromPage.LicenceConfirmed);
            fromPage.RealBoneConfirmed = true;
            fromPage.LicenceConfirmed = true;
            _wizard.Fill(fromPage);
            _wizard.GoTo(3);
            await Snapshot("wizard-4-check-evidence-from-page");
            Check("page look-up: the import of a scan filed from its page starts", _wizard.StartImport());
            await WaitWhileBusy();
            Bones.Core.Import.ImportOutcome? sidedOutcome = _wizard.LastOutcome;
            if (sidedOutcome is { Ok: false }) GD.Print("  " + sidedOutcome.Error);
            Specimen? sidedRecord = PackLoader.Load(packCopy).Pack!.Specimens.FirstOrDefault(s => s.Id == sidedOutcome?.SpecimenId);
            Check("page look-up: the scan's record keeps what the page said: date published, counts, licence, tags, the wording that the bone is real, and that the page states the side",
                sidedOutcome is { Ok: true } && sidedRecord is { Bone: "hip_bone_r" }
                && sidedRecord.Provenance.Notes.Contains("published 2020-01-02") && sidedRecord.Provenance.Notes.Contains("4 triangles and 2 points")
                && sidedRecord.Provenance.Notes.Contains("tags anatomy, pelvis, artec") && sidedRecord.Provenance.Notes.Contains("licence Creative Commons Attribution (" + CcBy + ")")
                && sidedRecord.Provenance.Notes.Contains("The page says: \"Real human os coxa from the self-test collection.\"")
                && sidedRecord.Provenance.Notes.Contains("The side of the body is as the page's title states it."));
            string sidedSettings = sidedRecord == null ? "" : ModelSettingsStore.PathFor(packCopy, sidedRecord);
            Check("page look-up: the model's settings record that the side was stated by the source",
                sidedSettings.Length > 0 && File.Exists(sidedSettings) && ModelSettingsStore.Load(sidedSettings, out string sidedProblem).SideBasis == SideBasis.StatedBySource && sidedProblem.Length == 0);

            OpenWithWeb();
            _wizard.LookUp(femurPage);
            await WaitWhileBusy();
            Check("page look-up: 'Human Femur' offers both femurs, chooses neither, and notes for the anatomist that the source does not state the side",
                _wizard.Reading is { BoneId: "", Candidates.Count: 2 } && _wizard.BoneId == "" && _wizard.BuildRequest().ReviewNote == "Side is not stated by the source.");
            _wizard.GoTo(1);
            await Snapshot("wizard-2-side-not-stated");

            OpenWithWeb();
            _wizard.LookUp(fetalPage);
            await WaitWhileBusy();
            Check("page look-up: 'fetal' in the title makes it a juvenile specimen with the page's wording as the age",
                _wizard.BuildRequest() is { Kind: SpecimenKind.Juvenile, BoneId: "mandible" } fetal && fetal.Age.StartsWith("fetal"));

            OpenWithWeb();
            _wizard.LookUp(eitherPage);
            await WaitWhileBusy();
            Check("page look-up: 'C3 or C4' is left for a person to choose, with a note that the source does not settle it",
                _wizard.BoneId == "" && _wizard.Reading is { Candidates.Count: 2 } && _wizard.BuildRequest().ReviewNote.Contains("does not settle which bone"));

            // A page that does not exist, and an archive with no scan in it: said plainly, nothing breaks.
            OpenWithWeb();
            _wizard.LookUp("https://sketchfab.com/3d-models/no-such-model-" + new string('e', 32));
            await WaitWhileBusy();
            Check("page look-up: a page that does not exist leaves the form usable", _wizard.Record == null && !_wizard.IsBusy);
            Check("page look-up: with no page, there is no download to look for", !_wizard.UseDownloadedArchive());
            ImportFixtures.WriteDownload(browser, "no-scan-inside", "Pictures", new[] { Path.Combine(boxFolder, "box.png") });
            _wizard.ChooseScan(Path.Combine(browser, "no-scan-inside.zip"));
            await WaitWhileBusy();
            Check("download: an archive with no scan file in it is reported, and nothing is chosen", _wizard.ScanFile == "" && _wizard.Facts == null);
            await Snapshot("wizard-1-archive-without-scan");

            // ---- The download service: the site's converted copy is fetched with the person's own token,
            // filed under downloads/, read, and checked against the page like any other file.
            OpenWithWeb();
            string tokenFile = Path.Combine(project, "token-settings.cfg");
            _wizard.TokenFileForTesting = tokenFile;
            _wizard.LookUp(goodPage);
            await WaitWhileBusy();
            Check("download service: without a token nothing is asked for", !_wizard.FetchConvertedCopy() && !_wizard.IsBusy);
            string serviceAddress = "https://api.sketchfab.com/v3/models/" + new string('a', 32) + "/download";
            const string signedAddress = "https://files.example.net/signed/human-test-bone.glb?expires=300";
            const string testToken = "selftest0123456789abcdef01234567";
            string convertedSource = Path.Combine(project, "converted-by-the-site.glb");
            Bones.Core.Import.GlbWriter.Write(convertedSource, Bones.Core.Import.ScanReader.Read(box), "box", File.ReadAllBytes(Path.Combine(boxFolder, "box.png")), "image/png");
            web.Files[signedAddress] = File.ReadAllBytes(convertedSource);
            _wizard.SetToken(testToken, remember: true);
            _wizard.FetchConvertedCopy();
            await WaitWhileBusy();
            Check("download service: a model the service has no download for is said plainly, and the form stays usable",
                !_wizard.IsBusy && _wizard.RecordCaution.Contains("has no download for this model") && !_wizard.UsesConvertedCopy);
            web.Pages[serviceAddress] = "{\"glb\":{\"url\":\"" + signedAddress + "\",\"size\":" + new FileInfo(convertedSource).Length + ",\"expires\":300}}";
            Check("download service: with a token, the converted copy is asked for", _wizard.FetchConvertedCopy());
            await WaitWhileBusy();
            string convertedFile = Path.Combine(downloadsRoot, "Self_Tester", "human-test-bone-sketchfab.glb");
            Check("download service: the copy is filed in the author's folder under the model's name, and used as the scan",
                File.Exists(convertedFile) && _wizard.ScanFile == convertedFile && _wizard.UsesConvertedCopy && _wizard.Facts is { Triangles: 12, HasTextureCoordinates: true });
            Check("download service: it is checked against the page like any other file", _wizard.FileMatchesPage == true);
            Check("download service: the token goes to the site's own service only, never to the address the file comes from",
                web.SignIn[serviceAddress] == "Token " + testToken && web.SignIn[signedAddress] == "");
            await Snapshot("wizard-1-download-service");
            fromPage = _wizard.BuildRequest();
            fromPage.BoneId = "hyoid";
            fromPage.Units = "cm";
            fromPage.RealBoneConfirmed = true;
            fromPage.LicenceConfirmed = true;
            _wizard.Fill(fromPage);
            _wizard.GoTo(3);
            Check("download service: an import from the converted copy starts", _wizard.StartImport());
            await WaitWhileBusy();
            Bones.Core.Import.ImportOutcome? convertedOutcome = _wizard.LastOutcome;
            if (convertedOutcome is { Ok: false }) GD.Print("  " + convertedOutcome.Error);
            Specimen? convertedRecord = PackLoader.Load(packCopy).Pack!.Specimens.FirstOrDefault(s => s.Id == convertedOutcome?.SpecimenId);
            Check("download service: the scan's record says the site's converted copy was used, not the author's original file",
                convertedOutcome is { Ok: true } && convertedRecord != null && convertedRecord.Provenance.Notes.Contains("own converted copy of the model")
                && convertedRecord.Provenance.Notes.Contains("the author's original file was not used") && convertedRecord.Provenance.Notes.Contains("human-test-bone-sketchfab.glb")
                && convertedRecord.Provenance.Notes.Contains("Colour texture from"));
            Check("download service: a remembered token is kept in the app's own settings and nowhere in the project",
                File.ReadAllText(tokenFile).Contains(testToken) && !File.ReadAllText(Path.Combine(packCopy, "specimens.json")).Contains(testToken)
                && !File.ReadAllText(Path.Combine(downloadsRoot, "Self_Tester", "credits.txt")).Contains(testToken));
            _wizard.SetToken(testToken, remember: false);
            Check("download service: unticking 'Remember' forgets the token", !File.ReadAllText(tokenFile).Contains(testToken));
            _wizard.SetToken("", remember: false);

            // ---- A bone with two scans: the list shows both, and each can be opened.
            _wizard.Open(PackLoader.Load(packCopy).Pack!, packCopy);
            _wizard.ChooseScan(box);
            await WaitWhileBusy();
            fromCredits.Licence = "CC BY 4.0";
            fromCredits.HasWrittenPermission = false;
            fromCredits.Kind = SpecimenKind.Juvenile;
            fromCredits.Age = "self-test age";
            _wizard.Fill(fromCredits);
            Check("import form: a second scan of the same bone starts", _wizard.StartImport());
            await WaitWhileBusy();
            string secondId = _wizard.LastOutcome?.SpecimenId ?? "";
            Check("import: the second scan of a bone gets its own id", _wizard.LastOutcome is { Ok: true } && secondId == "vomer_self_test_test_box_2");
            _wizard.Close();

            // ---- Units: the form looks in the file for them, and says when it finds none.
            string statedObj = Path.Combine(Path.GetDirectoryName(box)!, "stated-units.obj");
            File.WriteAllText(statedObj, "# Units: cm\nv 0 0 0\nv 3 0 0\nv 3 2 0\nv 0 2 0\nf 1 2 3\nf 1 3 4\n");
            _wizard.Open(copy, packCopy);
            _wizard.ChooseScan(box);
            await WaitWhileBusy();
            string noteForBox = _wizard.UnitsNote;
            bool boxChecked = _wizard.BuildRequest().UnitsChecked;
            _wizard.ChooseScan(statedObj);
            await WaitWhileBusy();
            Check("import form: units stated in the file are chosen for the person; a file that states none gets a plain warning about the scale",
                noteForBox.Contains("does not say which units") && !boxChecked && _wizard.UnitsChosen == "cm" && _wizard.UnitsNote.Contains("states its units") && _wizard.UnitsNote.Contains("centimetres"));
            _wizard.Close();
            LoadPack(packCopy);
            SelectInList(secondId);
            await Snapshot("browser-two-scans-of-one-bone");
            Check("browser: a bone with two scans lists both, and the chosen one is shown",
                _tree.GetSelected()?.GetMetadata(0).AsString() == SpecimenPrefix + secondId
                && _tree.GetSelected()?.GetParent()?.GetChildCount() == 2 + (_pack?.SpecimensOf("vomer").Count(s => s.Generic) ?? 0)
                && _subject != null && _statusLabel.Text.Contains("juvenile, self-test age"));
            LoadPack();

            // ---- Optional: a dry run on real scan files, named on the command line as
            // "--selftest-scan=<file>". They are imported into the temporary copy only.
            foreach (string argument in OS.GetCmdlineUserArgs().Where(a => a.StartsWith("--selftest-scan=")))
            {
                string scanFile = argument["--selftest-scan=".Length..];
                ulong began = Time.GetTicksMsec();
                Bones.Core.Import.ImportOutcome dryRun = await System.Threading.Tasks.Task.Run(() => Bones.Core.Import.ImportPipeline.Run(
                    new Bones.Core.Import.ImportRequest
                    {
                        ScanFile = scanFile, BoneId = "sacrum", Source = "Dry run " + Path.GetFileNameWithoutExtension(scanFile), Licence = "CC BY 4.0",
                        Attribution = "Dry run", Method = "CT", Units = "mm", RealBoneConfirmed = true, LicenceConfirmed = true,
                    },
                    packCopy, new EngineImportServices()));
                GD.Print($"  dry run of {Path.GetFileName(scanFile)}: {(dryRun.Ok ? "imported" : "refused: " + dryRun.Error)} in {(Time.GetTicksMsec() - began) / 1000.0:0.0} s");
                foreach (string line in dryRun.Summary) GD.Print("    " + line);
                Node3D? dryScene = dryRun.Ok ? MeshLoader.LoadGlb(Path.Combine(packCopy, "specimens", dryRun.SpecimenId, "display.glb"), out _) : null;
                Check($"dry run: {Path.GetFileName(scanFile)} imports and loads", dryScene != null);
                if (dryScene != null)
                {
                    ShowSubject(dryScene, "Dry run");
                    long size = new FileInfo(Path.Combine(packCopy, "specimens", dryRun.SpecimenId, "display.glb")).Length;
                    GD.Print($"    shown: {_meshes.Sum(m => m.Mesh.GetFaces().Length / 3):N0} triangles, radius {_subjectRadius:0.0} mm, pack file {size / 1048576.0:0.0} MB");
                    string keep = System.Environment.GetEnvironmentVariable("BONES_SELFTEST_KEEP") ?? "";
                    if (keep.Length > 0)
                        File.Copy(Path.Combine(packCopy, "specimens", dryRun.SpecimenId, "display.glb"), Path.Combine(keep, Path.GetFileNameWithoutExtension(scanFile) + ".glb"), true);
                }
            }

            _wizard.Close();
            _wizard.Imported -= CountImport;
            Check("import form: closes", !_wizard.Visible);
        }
        finally
        {
            try { Directory.Delete(project, recursive: true); }
            catch (IOException) { }
        }

        Check("import self-test: the real pack's records were not touched",
            File.ReadAllText(Path.Combine(_packDirectory, "specimens.json")) == realRecords);

        // The import events above made the browser read the real pack again; make sure it still works.
        LoadPack();
        Specimen? any = _pack?.Specimens.FirstOrDefault();
        if (any != null)
        {
            SelectInList(any.Id);
            foreach (Specimen each in _pack!.Specimens)
            {
                SelectInList(each.Id);
                await Snapshot("browser-" + each.Id);
            }
            SelectInList(any.Id);
            Check("browser: a scan can be found and shown from the list after a reload",
                _subject != null && _tree.GetSelected()?.GetMetadata(0).AsString() is { } chosen
                && (chosen == any.Bone || chosen == SpecimenPrefix + any.Id));
        }
    }
}
