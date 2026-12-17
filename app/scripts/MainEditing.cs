// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bones.Core;
using Bones.Core.Library;
using Godot;

namespace Bones;

/// <summary>
/// A person's own text over the collection's, and renaming their own
/// scans (the rework plan's R-20, the data part). Names, titles, details
/// and notes are kept in the person's data folder and shown in place of
/// the shipped text, each with its original kept; a rename of one of their
/// own scans takes everything that names it along, and can be taken back.
/// The screens to edit them follow the editing mock-up (M7); until then
/// nothing in the window offers them, and with nothing written the window
/// looks exactly as before.
/// </summary>
public partial class Main
{
    private PersonalEdits _edits = new();
    private string? _editsFileOverride;
    /// <summary>The renames done in this sitting, the latest last: taken back one at a time.</summary>
    private readonly List<RenamePlan> _renamesDone = new();
    private string _lastRename = "";

    /// <summary>The person's own names, titles and notes are kept on this computer. Test runs keep none unless they name a file.</summary>
    private string EditsFile() => _editsFileOverride ?? (LayoutIsKept ? Path.Combine(OS.GetUserDataDir(), PersonalEdits.FileName) : "");

    private void LoadEdits()
    {
        _edits = PersonalEdits.Load(EditsFile(), out string problem);
        if (problem.Length > 0) GD.PrintErr(problem);
    }

    private bool SaveEdits()
    {
        try
        {
            _edits.Save(EditsFile());
            return true;
        }
        catch (System.Exception e) when (e is IOException or System.UnauthorizedAccessException)
        {
            GD.PrintErr("Your own names, titles and notes could not be saved: " + e.Message);
            return false;
        }
    }

    /// <summary>The names the person has given bones are shown in place of the standard ones.</summary>
    private void ApplyOwnNames()
    {
        if (_pack != null) _pack.PersonalNames = _edits.BoneNames();
    }

    // ---- What is shown ------------------------------------------------------------

    /// <summary>A scan's title as the collection gives it: its bone's name (as the person calls it) and the bone's Latin name.</summary>
    private string OriginalTitle(Specimen scan)
    {
        if (_pack?.BoneById(scan.Bone) is not { } bone) return scan.Id;
        return _pack.BoneDisplayName(bone) + (bone.Latin.Length > 0 ? $"  ({bone.Latin})" : "");
    }

    /// <summary>A scan's details as the collection gives them: kind and source, or that it is the person's own; then anything awaiting review.</summary>
    private string OriginalDetails(Specimen scan)
    {
        string review = scan.Review.Length > 0 ? $"\nNeeds review: {scan.Review}" : "";
        return (_pack != null && _pack.IsOwn(scan)
            ? $"{scan.Provenance.Source}. For your own use; not part of the collection."
            : $"{DescribeKind(scan)}. Source: {scan.Provenance.Source}") + review;
    }

    private string ScanTitle(Specimen scan) => _edits.Show(EditSubject.Scan, scan.Id, PersonalEdits.Title, OriginalTitle(scan));

    private string ScanDetails(Specimen scan) => _edits.Show(EditSubject.Scan, scan.Id, PersonalEdits.Details, OriginalDetails(scan));

    /// <summary>The name and the lines under it, for a scan on show.</summary>
    private string ScanLabel(Specimen scan) => $"{ScanTitle(scan)}\n{ScanDetails(scan)}";

    /// <summary>The original of a piece of text, as "Put back the original" would give it back.</summary>
    private string OriginalOf(EditSubject subject, string id, string field)
    {
        if (field == PersonalEdits.Note) return "";
        if (subject == EditSubject.Bone) return _pack?.BoneById(id) is { } bone ? _pack.StandardDisplayName(bone) : id;
        if (ScanById(id) is not { } scan) return "";
        return field == PersonalEdits.Title ? OriginalTitle(scan) : OriginalDetails(scan);
    }

    // ---- Changing ------------------------------------------------------------------

    /// <summary>
    /// Change a piece of the person's own text, keep it, and show it at
    /// once wherever it is shown. Returns why nothing changed, or empty.
    /// (For the editing screens of mock-up M7: nothing in the window calls
    /// it yet.)
    /// </summary>
    private string SetOwnText(EditSubject subject, string id, string field, string text)
    {
        string problem = _edits.Set(subject, id, field, text, OriginalOf(subject, id, field));
        if (problem.Length > 0) return problem;
        SaveEdits();
        OwnTextChanged();
        return "";
    }

    /// <summary>Put a piece of text back as the collection gives it (a note is cleared). Returns false if it was not changed.</summary>
    private bool PutBackOwnText(EditSubject subject, string id, string field)
    {
        if (!_edits.PutBack(subject, id, field)) return false;
        SaveEdits();
        OwnTextChanged();
        return true;
    }

    /// <summary>Take back the last change to the person's own text. Returns false if there was none.</summary>
    private bool UndoOwnText()
    {
        if (!_edits.Undo()) return false;
        SaveEdits();
        OwnTextChanged();
        return true;
    }

    /// <summary>Show the person's text wherever it is shown: the bone list, the bookmarks, and the title over the scan on show.</summary>
    private void OwnTextChanged()
    {
        ApplyOwnNames();
        RefreshLists();
        if (_specimenOnShow != null && _subject != null && ScanById(_specimenOnShow.Id) is { } scan)
        {
            _subjectLabel = ScanLabel(scan);
            UpdateStatus();
        }
    }

    // ---- Renaming one of the person's own scans ----------------------------------------

    private ScanPlaces RenamePlaces() => new()
    {
        Store = OwnStore(), LibraryFolder = OwnStore(), MarksFile = MarksFile(), BookmarksFile = BookmarksFile(),
        EditsFile = EditsFile(), KeptFolder = MapStoreFolder(), NotesFolder = NotesFolder(),
    };

    private ScanRecords RenameRecords() => new() { Library = _library, Marks = _marks, Bookmarks = _bookmarks, Edits = _edits };

    /// <summary>
    /// Rename one of the person's own scans: its file on disk, with
    /// everything that names it (bookmarks, ratings, colour codes, the scans
    /// set aside, the last scan, the scans kept ready, maps kept, the model
    /// folders' list, their own text). Returns why it was not renamed, or
    /// empty. (For the editing screens of mock-up M7: nothing in the window
    /// calls it yet.)
    /// </summary>
    private string RenameOwnScan(string scanId, string newName)
    {
        if (_pack == null) return "There is no collection to rename in.";
        if (OwnStore().Length == 0) return "Your own scans are not kept on this computer in this run.";
        RenamePlan plan = ScanRename.Plan(_pack, RenamePlaces(), RenameRecords(), scanId, newName);
        if (!plan.Ok) return plan.Problem;
        string problem = DoRename(plan);
        if (problem.Length == 0) _renamesDone.Add(plan);
        _lastRename = problem.Length == 0 ? plan.Summary : problem;
        return problem;
    }

    /// <summary>Take back the last rename. Returns why it could not be, or empty.</summary>
    private string UndoRename()
    {
        if (_renamesDone.Count == 0) return "There is no rename to take back.";
        RenamePlan back = ScanRename.PlanBack(_renamesDone[^1], RenameRecords());
        if (!back.Ok) return back.Problem;
        string problem = DoRename(back);
        if (problem.Length == 0) _renamesDone.RemoveAt(_renamesDone.Count - 1);
        _lastRename = problem.Length == 0 ? "Taken back: " + back.Summary : problem;
        return problem;
    }

    private string DoRename(RenamePlan plan)
    {
        if (_pack == null) return "There is no collection to rename in.";
        if (_reading != null) return "The model folders are being read. Rename the scan once that has finished.";
        Specimen? scan = ScanById(plan.ScanId);
        string file = scan != null ? ScanFileOf(_pack, scan) : "";
        if (file.Length > 0 && _scanLoads.Any(l => l.Path == file && !l.Task.IsCompleted)) return "The scan is still being read. Rename it once it is on show.";

        // Nothing of the scan may be in use while its files move: it is put away, and its maps stop being prepared.
        bool onShow = _specimenOnShow?.Id == plan.ScanId;
        if (onShow)
        {
            System.Threading.Tasks.Task? preparing = _prepTask;
            StopPreparingMaps();
            try { preparing?.Wait(2000); }
            catch (System.AggregateException) { }
            ShowNothing(scan != null ? ScanTitle(scan) : plan.OldName);
        }
        if (file.Length > 0) _scanCache.Drop(file);

        string problem = ScanRename.Apply(plan, RenamePlaces(), RenameRecords());
        if (problem.Length == 0)
        {
            if (_lastScan == plan.ScanId)
            {
                _lastScan = plan.NewId;
                if (LayoutIsKept) SaveLayout();
            }
            if (_scaleWarningHidden.Remove(plan.ScanId)) _scaleWarningHidden.Add(plan.NewId);
            _guesses.Remove(plan.ScanId);
            // What was done to the bookmarks before names the old id; it is not to be put back over the rename.
            _bookmarksPanel?.ForgetUndo();
        }
        LoadPack(_packDirectory);
        if (onShow) SelectInList(problem.Length == 0 ? plan.NewId : plan.ScanId);
        return problem;
    }
}
