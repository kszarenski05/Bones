// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Bones.Core.Import;
using Bones.Core.Library;
using Bones.Import;
using Bones.Library;
using Godot;

namespace Bones;

/// <summary>
/// The part of the main screen that deals with model folders: the folders
/// on this computer that scans are read from, the person's own scans that
/// come from them, assigning a scan to its bone, and the page of sources
/// and licences.
/// </summary>
public partial class Main
{
    private LibraryState _library = new();
    private string? _ownStoreOverride;
    private ModelFoldersWindow _foldersWindow = null!;
    private AssignWindow _assignWindow = null!;
    private SourcesWindow _sourcesWindow = null!;
    private readonly IImportServices _libraryServices = new EngineImportServices();

    /// <summary>Reading in the background: the state it is working on, and what it has done.</summary>
    private Task<(LibraryState State, int Read, int Unknown, int Failed)>? _reading;
    private volatile string _readingProgress = "";

    /// <summary>
    /// Where the person's own scans are kept: in the app's data folder on
    /// this computer, outside the pack. Test runs have none unless they
    /// name a folder of their own.
    /// </summary>
    private string OwnStore() => _ownStoreOverride ?? (LayoutIsKept ? Path.Combine(OS.GetUserDataDir(), "my-scans") : "");

    private void LoadLibrary()
    {
        string store = OwnStore();
        if (store.Length == 0)
        {
            _library = new LibraryState();
            return;
        }
        _library = ModelLibrary.Load(store, out string problem);
        if (problem.Length > 0) GD.PrintErr("Model folders: " + problem);
    }

    private void SaveLibrary()
    {
        string store = OwnStore();
        if (store.Length == 0) return;
        try
        {
            ModelLibrary.Save(store, _library);
        }
        catch (System.Exception e) when (e is IOException or System.UnauthorizedAccessException)
        {
            GD.PrintErr("Model folders: the list could not be saved. " + e.Message);
        }
    }

    private void BuildLibraryWindows()
    {
        _foldersWindow = new ModelFoldersWindow { Name = "ModelFolders" };
        AddChild(_foldersWindow);
        _foldersWindow.FoldersChanged += SaveLibrary;
        _foldersWindow.ReadWanted += StartReadingFolders;
        _assignWindow = new AssignWindow { Name = "AssignBone" };
        AddChild(_assignWindow);
        _assignWindow.Assigned += OnAssigned;
        // Assign to a bone… on the map (G4-uses): the whole skeleton beside the list, sharing the navigator's meshes.
        AddFigure(_assignWindow.Figure);
        _assignWindow.HasScan = bone => _pack != null && SkeletonMap.LookOf(_pack, bone, s => _marks.IsIgnored(s.Id)) == MapBoneLook.HasScan;
        _sourcesWindow = new SourcesWindow { Name = "Sources" };
        AddChild(_sourcesWindow);
    }

    private void OpenModelFolders()
    {
        _foldersWindow.ForBuilders = IsAuthoring();
        _foldersWindow.Show(_library, _reading != null, _reading != null ? _readingProgress : _lastReading);
        _foldersWindow.PopupCentered();
    }

    private void OpenSources()
    {
        if (_pack == null) return;
        // Sites added there go into the collection's list when building it, otherwise into the person's own (D-091).
        _sourcesWindow.ForBuilders = IsAuthoring();
        _sourcesWindow.PackSitesFile = Path.Combine(_pack.Directory, SiteFile.PackFileName);
        _sourcesWindow.OwnSitesFile = SitesFile();
        _sourcesWindow.Open(_pack);
    }

    /// <summary>For the self-test: where the person's own list of sites is kept, in place of theirs.</summary>
    private string? _sitesFileOverride;

    /// <summary>The person's own list of sites, kept on this computer. Test runs do not touch it.</summary>
    private string SitesFile() => _sitesFileOverride ?? (LayoutIsKept ? Path.Combine(OS.GetUserDataDir(), SiteFile.OwnFileName) : "");

    // ---- Reading the folders --------------------------------------------------

    /// <summary>
    /// Read every file in the model folders that has not been read yet. It
    /// runs in the background, on a copy of the list, so the app stays in
    /// use meanwhile; the bone list is brought up to date at the end.
    /// </summary>
    private void StartReadingFolders()
    {
        string store = OwnStore();
        if (_reading != null || _pack == null || store.Length == 0 || _library.Folders.Count == 0) return;
        ContentPack pack = _pack;
        string packDirectory = _packDirectory;
        bool builder = IsAuthoring();
        LibraryState state = ModelLibrary.Copy(_library);
        IImportServices services = _libraryServices;
        _readingProgress = "Looking in the folders…";
        _reading = Task.Run(() =>
        {
            int read = 0, unknown = 0, failed = 0;
            foreach (ModelFolder folder in state.Folders.ToList())
            {
                // Only someone building the content may feed the pack; for anyone else every scan is their own.
                ModelFolder rules = builder ? folder : new ModelFolder { Path = folder.Path, IncludeSubfolders = folder.IncludeSubfolders, Units = folder.Units, LeaveOut = folder.LeaveOut };
                List<string> waiting;
                try
                {
                    // Models are downloaded as archives: each .zip in the folder is unpacked beside itself first, and its scan files are then read like any others.
                    _readingProgress = $"Looking for archives in {Path.GetFileName(folder.Path.TrimEnd('\\', '/'))}…";
                    failed += ModelLibrary.UnpackArchives(state, rules, stage => _readingProgress = stage + "…").Failed;
                    waiting = ModelLibrary.Waiting(state, rules);
                }
                catch (System.Exception e) when (e is IOException or System.UnauthorizedAccessException)
                {
                    GD.PrintErr($"Model folders: '{folder.Path}' could not be looked through. {e.Message}");
                    continue;
                }
                for (int i = 0; i < waiting.Count; i++)
                {
                    string name = Path.GetFileName(waiting[i]);
                    _readingProgress = $"Reading {name} ({i + 1} of {waiting.Count} in {Path.GetFileName(folder.Path.TrimEnd('\\', '/'))})…";
                    LibraryFile entry;
                    try
                    {
                        entry = ModelLibrary.Read(pack, packDirectory, store, state, rules, waiting[i], services, stage => _readingProgress = $"{name}: {stage}");
                    }
                    catch (System.Exception e)
                    {
                        // One bad file must not stop the rest.
                        entry = state.Files.FirstOrDefault(f => f.File == waiting[i]) ?? new LibraryFile { File = waiting[i] };
                        if (!state.Files.Contains(entry)) state.Files.Add(entry);
                        entry.State = "failed";
                        entry.Note = $"{name}: could not be read. {e.Message}";
                    }
                    if (entry.State == "failed") failed++;
                    else
                    {
                        read++;
                        if (!entry.InPack && entry.Note.Contains("Unknown bones")) unknown++;
                    }
                }
            }
            return (state, read, unknown, failed);
        });
        _foldersWindow.SetProgress(_readingProgress, busy: true);
    }

    /// <summary>What the last reading of the folders did, in words.</summary>
    private string _lastReading = "";

    private void PollLibrary()
    {
        if (_reading == null) return;
        if (!_reading.IsCompleted)
        {
            if (_foldersWindow.Visible) _foldersWindow.SetProgress(_readingProgress, busy: true);
            return;
        }
        Task<(LibraryState State, int Read, int Unknown, int Failed)> done = _reading;
        _reading = null;
        if (done.IsFaulted)
        {
            _lastReading = "The folders could not be read: " + (done.Exception?.GetBaseException().Message ?? "unknown problem");
            GD.PrintErr("Model folders: " + _lastReading);
            _foldersWindow.Show(_library, busy: false, _lastReading);
            return;
        }
        (LibraryState state, int read, int unknown, int failed) = done.Result;
        _library = state;
        SaveLibrary();
        _lastReading = read + failed == 0 ? "Nothing new in the folders."
            : $"{read} new scan{(read == 1 ? "" : "s")} read"
              + (unknown > 0 ? $"; {unknown} under Unknown bones, waiting to be assigned" : "")
              + (failed > 0 ? $"; {failed} could not be read" : "") + ".";
        _foldersWindow.Show(_library, busy: false, _lastReading);
        if (read == 0) return;

        // New scans: list them, and stay on the scan that was on show.
        string onShow = _specimenOnShow?.Id ?? "";
        LoadPack(_packDirectory);
        if (onShow.Length > 0) SelectInList(onShow);
    }

    // ---- Assigning a scan to its bone ------------------------------------------

    private void OpenAssign()
    {
        if (_specimenOnShow is { } scan) OpenAssignFor(scan);
    }

    /// <summary>Ask which bone one of the person's scans is. The scan need not be on show. The search starts from what its name suggested.</summary>
    private void OpenAssignFor(Specimen scan)
    {
        if (_pack == null || !_pack.IsOwn(scan)) return;
        string search = scan.Bone != ContentPack.UnknownBoneId ? "" : GuessOf(scan).Search;
        // Named by its own file, as the person knows it (G4-uses: Assign "odd thing.ply" to a bone); else by its title.
        string named = _library.Files.FirstOrDefault(f => f.Scan == scan.Id) is { File.Length: > 0 } entry ? Path.GetFileName(entry.File) : ScanTitle(scan);
        _assignWindow.Open(_pack, scan, search, named);
    }

    /// <summary>
    /// File one of the person's own scans under the bone they chose. When
    /// it came from a folder that feeds the pack and the pack's conditions
    /// are now met, it moves into the pack, keeping its set-up.
    /// </summary>
    private void OnAssigned(string scanId, string boneId)
    {
        if (_pack == null || _pack.Specimens.FirstOrDefault(s => s.Id == scanId) is not { } scan || !_pack.IsOwn(scan)) return;
        if (_pack.BoneById(boneId) is not { } bone) return;
        if (_reading != null)
        {
            Notice("The model folders are being read. Assign the scan once that has finished.");
            return;
        }
        string store = OwnStore();
        if (!ModelLibrary.Assign(_pack, store, scanId, boneId)) return;

        // The names of the views follow the bone's side, as they do when the side is changed.
        string settingsPath = ModelSettingsStore.PathFor(store, scan);
        if (File.Exists(settingsPath))
        {
            ModelSettings settings = ModelSettingsStore.Load(settingsPath, out _);
            if (settings.TermSet.Length == 0) settings.TermSet = AnatomicalFrame.DefaultTermSet(_pack, bone);
            DirectionLabels fitting = AnatomicalFrame.LabelsFor(settings.TermSet, bone.Side);
            settings.Labels.Right = fitting.Right;
            settings.Labels.Left = fitting.Left;
            ModelSettingsStore.Save(settingsPath, settings);
        }

        string shown = scanId;
        LibraryFile? entry = _library.Files.FirstOrDefault(f => f.Scan == scanId && f.State == "read");
        ModelFolder? folder = entry != null ? ModelLibrary.FolderOf(_library, entry.File) : null;
        if (entry != null && folder != null && IsAuthoring() && File.Exists(entry.File) && ModelLibrary.WhyNotPack(folder, entry.File, boneId).Length == 0)
        {
            // Into the pack: read the file again as the pack wants it, then put the personal copy away.
            ShowNothing(_pack.BoneDisplayName(bone));
            ModelLibrary.Read(_pack, _packDirectory, store, _library, folder, entry.File, _libraryServices, null, boneOverride: boneId);
            if (entry.State == "read" && entry.Scan != scanId)
            {
                try
                {
                    List<Specimen> where = SpecimenStore.Read(entry.InPack ? _packDirectory : store);
                    if (where.FirstOrDefault(s => s.Id == entry.Scan) is { } moved && File.Exists(settingsPath))
                        File.Copy(settingsPath, ModelSettingsStore.PathFor(entry.InPack ? _packDirectory : store, moved), overwrite: true);
                    SpecimenStore.Remove(store, scanId);
                }
                catch (System.Exception e) when (e is IOException or System.UnauthorizedAccessException)
                {
                    GD.PrintErr($"Assigning '{scanId}': {e.Message}");
                }
                shown = entry.Scan;
            }
        }
        else if (entry != null)
        {
            entry.Note = $"{Path.GetFileName(entry.File)}: assigned by you to {_pack.BoneDisplayName(bone)}.";
        }
        SaveLibrary();
        LoadPack(_packDirectory);
        SelectInList(shown);
    }
}
