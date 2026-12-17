// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bones.Core.Import;
using Bones.Core.Library;
using static Bones.Core.Tests.Program;

namespace Bones.Core.Tests;

/// <summary>
/// A person's own text over the collection's (names, titles, details,
/// notes), and renaming one of their own scans with everything that names
/// it (R-20's data part).
/// </summary>
public static class EditingTests
{
    public static void Run(ContentPack pack)
    {
        OwnText(pack);
        Renaming(pack);
    }

    // ---- A person's own text ------------------------------------------------------------

    private static void OwnText(ContentPack pack)
    {
        const EditSubject Scan = EditSubject.Scan, Bone = EditSubject.Bone;
        PersonalEdits edits = new();
        DateTime when = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

        Check("own text: nothing changed shows the original", edits.Show(Scan, "humerus_l_kontny", PersonalEdits.Title, "Humerus (left)") == "Humerus (left)"
            && !edits.IsEdited(Scan, "humerus_l_kontny", PersonalEdits.Title) && edits.Count == 0);

        string said = edits.Set(Scan, "humerus_l_kontny", PersonalEdits.Title, "  Short humerus,\r\nVarna  ", "Humerus (left)", when);
        Check("own text: a scan's title can be changed; shown in place of the original, on one line, without spaces at the ends",
            said == "" && edits.Show(Scan, "humerus_l_kontny", PersonalEdits.Title, "Humerus (left)") == "Short humerus, Varna"
            && edits.EditOf(Scan, "humerus_l_kontny", PersonalEdits.Title) is { Original: "Humerus (left)", Changed: "2026-12-01T12:00:00Z" });

        Check("own text: the original is kept and put back on asking",
            edits.PutBack(Scan, "humerus_l_kontny", PersonalEdits.Title) && edits.Show(Scan, "humerus_l_kontny", PersonalEdits.Title, "Humerus (left)") == "Humerus (left)"
            && edits.Count == 0 && !edits.PutBack(Scan, "humerus_l_kontny", PersonalEdits.Title));

        edits.Set(Scan, "humerus_l_kontny", PersonalEdits.Details, "Mine", "reference scan. Source: Andreas Kontny");
        edits.Set(Scan, "humerus_l_kontny", PersonalEdits.Details, "reference scan. Source: Andreas Kontny  ", "reference scan. Source: Andreas Kontny");
        Check("own text: changing a text back to the original is the same as putting it back", !edits.IsEdited(Scan, "humerus_l_kontny", PersonalEdits.Details) && edits.Count == 0);

        Check("own text: a name or title cannot be left empty; nothing changes",
            edits.Set(Bone, "humerus_l", PersonalEdits.Name, "   ", "Humerus (left)").Contains("cannot be left empty") && edits.Count == 0);
        Check("own text: only the pieces a scan or a bone has can be changed",
            edits.Set(Scan, "humerus_l_kontny", PersonalEdits.Name, "x", "y").Length > 0 && edits.Set(Bone, "humerus_l", PersonalEdits.Title, "x", "y").Length > 0
            && edits.Set(Bone, "", PersonalEdits.Name, "x", "y").Length > 0 && edits.Count == 0);
        Check("own text: limits on length are kept",
            edits.Set(Bone, "humerus_l", PersonalEdits.Name, new string('a', PersonalEdits.LongestName + 1), "Humerus (left)").Contains("the most is")
            && edits.Set(Bone, "humerus_l", PersonalEdits.Name, new string('a', PersonalEdits.LongestName), "Humerus (left)") == ""
            && edits.PutBack(Bone, "humerus_l", PersonalEdits.Name));
        Check("own text: characters that cannot be shown are refused", edits.Set(Scan, "s", PersonalEdits.Note, "a\u0007b", "").Length > 0 && edits.Count == 0);

        // Notes: free-form, any length, more than one line, no original.
        string note = "Compare the deltoid tuberosity\nwith the right one.\n\n\tSee lecture 4.";
        edits.Set(Scan, "humerus_l_kontny", PersonalEdits.Note, note + "\n\n", "ignored for notes");
        edits.Set(Bone, "humerus_l", PersonalEdits.Note, "Learn the grooves.", "");
        Check("own text: a note on a scan keeps its lines and tabs, without blank lines at the end", edits.NoteOf(Scan, "humerus_l_kontny") == note
            && edits.EditOf(Scan, "humerus_l_kontny", PersonalEdits.Note)!.Original == "");
        Check("own text: a note on a bone is apart from the notes on its scans", edits.NoteOf(Bone, "humerus_l") == "Learn the grooves." && edits.NoteOf(Scan, "humerus_r") == "");
        Check("own text: a note's length can run to a long essay", edits.Set(Bone, "femur_l", PersonalEdits.Note, new string('x', PersonalEdits.LongestNote), "") == ""
            && edits.Set(Bone, "femur_l", PersonalEdits.Note, "", "") == "" && edits.NoteOf(Bone, "femur_l") == "");
        Check("own text: clearing a note is putting it back", !edits.IsEdited(Bone, "femur_l", PersonalEdits.Note));
        Check("own text: what is written is found by the searches", edits.SearchText(Scan, "humerus_l_kontny").Contains("deltoid tuberosity") && edits.SearchText(Bone, "humerus_l") == "Learn the grooves.");

        // A bone's name for this person only: the standard name stays for answers and searches.
        Bone humerus = pack.BoneById("humerus_l")!;
        edits.Set(Bone, "humerus_l", PersonalEdits.Name, "Upper arm bone (L)", pack.BoneDisplayName(humerus));
        ContentPack named = pack.WithOwnScans("", Array.Empty<Specimen>());
        named.PersonalNames = edits.BoneNames();
        Check("own text: a bone's own name is shown in its place; its standard name is kept",
            named.BoneDisplayName(humerus) == "Upper arm bone (L)" && named.StandardDisplayName(humerus) == "Humerus (left)"
            && pack.BoneDisplayName(humerus) == "Humerus (left)" && named.BoneDisplayName(named.BoneById("humerus_r")!) == "Humerus (right)");
        Check("own text: the bone's own names go with the pack when the person's scans are added to it",
            named.WithOwnScans("", Array.Empty<Specimen>()).BoneDisplayName(humerus) == "Upper arm bone (L)");

        // The collection's text changes in a later version: the person's text stays, and the change can be told.
        edits.Set(Scan, "rib_2_l_uncg_imaging_lab", PersonalEdits.Details, "my details", "Source: UNCG");
        Check("own text: a change to the collection's own text since is noticed; the person's text is still shown",
            edits.OriginalChangedSince(Scan, "rib_2_l_uncg_imaging_lab", PersonalEdits.Details, "Source: UNCG Imaging Lab")
            && !edits.OriginalChangedSince(Scan, "rib_2_l_uncg_imaging_lab", PersonalEdits.Details, "Source: UNCG")
            && edits.Show(Scan, "rib_2_l_uncg_imaging_lab", PersonalEdits.Details, "Source: UNCG Imaging Lab") == "my details");

        // Taking back and putting back again; typing in a row is one step.
        PersonalEdits undoing = new();
        undoing.Set(Bone, "femur_l", PersonalEdits.Name, "T", "Femur (left)");
        undoing.Set(Bone, "femur_l", PersonalEdits.Name, "Th", "Femur (left)");
        undoing.Set(Bone, "femur_l", PersonalEdits.Name, "Thigh bone", "Femur (left)");
        undoing.EndRun();
        undoing.Set(Bone, "femur_l", PersonalEdits.Note, "long", "");
        Check("own text: the last change is taken back first", undoing.CanUndo && undoing.UndoWhat == "change the note on the bone" && undoing.Undo()
            && undoing.NoteOf(Bone, "femur_l") == "" && undoing.Show(Bone, "femur_l", PersonalEdits.Name, "Femur (left)") == "Thigh bone");
        Check("own text: typing a name letter by letter is taken back in one step", undoing.Undo() && !undoing.IsEdited(Bone, "femur_l", PersonalEdits.Name) && !undoing.CanUndo);
        Check("own text: what was taken back can be put back", undoing.Redo() && undoing.Show(Bone, "femur_l", PersonalEdits.Name, "Femur (left)") == "Thigh bone" && undoing.Redo() && undoing.NoteOf(Bone, "femur_l") == "long");
        Check("own text: putting back the original can itself be taken back", undoing.PutBack(Bone, "femur_l", PersonalEdits.Name) && undoing.Undo()
            && undoing.Show(Bone, "femur_l", PersonalEdits.Name, "Femur (left)") == "Thigh bone");
        Check("own text: everything on a bone can be put back at once, and taken back", undoing.PutBackAll(Bone, "femur_l") == 2 && undoing.Count == 0 && undoing.Undo() && undoing.Count == 2);

        // Kept on the computer.
        string folder = Path.Combine(Path.GetTempPath(), "bones-own-text-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string file = Path.Combine(folder, PersonalEdits.FileName);
            edits.Save(file);
            PersonalEdits read = PersonalEdits.Load(file, out string problem);
            Check("own text: kept in a file and read back the same", problem == "" && read.ToText() == edits.ToText() && read.NoteOf(Scan, "humerus_l_kontny") == note
                && read.Show(Bone, "humerus_l", PersonalEdits.Name, "Humerus (left)") == "Upper arm bone (L)");
            Check("own text: the file holds only what was written (nothing of taking back)", !File.ReadAllText(file).Contains("canUndo") && !File.ReadAllText(file).Contains("count")
                && !File.Exists(file + ".writing"));
            Check("own text: a missing file is nothing written yet", PersonalEdits.Load(Path.Combine(folder, "none.json"), out string none).Count == 0 && none == "");
            File.WriteAllText(file, "{ \"scans\": { \"a\": { \"fields\": { \"title\": { \"text\": \"same\", \"original\": \"same\" }, \"note\": { \"text\": \"\" }, \"colour\": { \"text\": \"x\" }, \"details\": { \"text\": \" kept \", \"original\": \"o\" } } } }, \"bones\": { \"\": { \"fields\": { \"name\": { \"text\": \"x\" } } } } }");
            PersonalEdits tidy = PersonalEdits.Load(file, out problem);
            Check("own text: pieces that cannot be used are left out when read (the same as the original, empty, unknown)",
                problem == "" && tidy.Count == 1 && tidy.Show(Scan, "a", PersonalEdits.Details, "o") == "kept" && tidy.Bones.Count == 0);
            File.WriteAllText(file, "{ this is not json");
            PersonalEdits damaged = PersonalEdits.Load(file, out problem);
            Check("own text: a damaged file is copied aside and reported; nothing is lost from it", damaged.Count == 0 && problem.Contains(".damaged")
                && File.ReadAllText(file + ".damaged") == "{ this is not json");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }

        Check("own text: holds no banned word", !WordList.Banned.In(new PersonalEdits().ToText()));
    }

    // ---- Renaming one of the person's own scans -------------------------------------------

    private sealed class Setup
    {
        public string Root = "", Models = "", Author = "", Store = "", Kept = "", Notes = "";
        public ScanPlaces Places = new();
        public ScanRecords Records = new();
        public ContentPack Pack = null!;
        public string File = "", Sibling = "", Other = "";
        public const string Id = "femur_l_own_femur_3";
        public const string OtherId = "humerus_r_own_humerus";
    }

    private static Specimen OwnRecord(string id, string bone, string fileName) => new()
    {
        Id = id, Bone = bone, Kind = SpecimenKind.Reference, Age = "not stated", Condition = "not stated",
        Meshes = new SpecimenMeshes { Display = $"specimens/{id}/display.glb" },
        Provenance = new Provenance { Source = ScanRename.OwnPrefix + fileName, Licence = "For your own use; not part of the collection that comes with the app", Units = "mm" },
    };

    private static Setup Make(ContentPack pack)
    {
        Setup s = new() { Root = Path.Combine(Path.GetTempPath(), "bones-rename-" + Guid.NewGuid().ToString("N")) };
        s.Models = Path.Combine(s.Root, "Scans");
        s.Author = Path.Combine(s.Models, "Smith");
        s.Store = Path.Combine(s.Root, "my-scans");
        s.Kept = Path.Combine(s.Root, "maps");
        s.Notes = Path.Combine(s.Root, "notes", "human-adult");
        foreach (string folder in new[] { s.Author, s.Kept, s.Notes, s.Store }) Directory.CreateDirectory(folder);

        s.File = Path.Combine(s.Author, "femur 3.stl");
        s.Sibling = Path.Combine(s.Author, "femur 3.obj");
        s.Other = Path.Combine(s.Author, "humerus.stl");
        File.WriteAllText(s.File, "solid femur\nendsolid femur\n");
        File.WriteAllText(s.Sibling, "# the same femur in another format\n");
        File.WriteAllText(s.Other, "solid humerus\nendsolid humerus\n");
        File.WriteAllText(Path.Combine(s.Author, "taken.stl"), "solid taken\nendsolid taken\n");
        File.WriteAllText(Path.Combine(s.Author, "clash.obj"), "# another model\n");

        SpecimenStore.Append(s.Store, OwnRecord(Setup.Id, "femur_l", "femur 3.stl"));
        SpecimenStore.Append(s.Store, OwnRecord(Setup.OtherId, "humerus_r", "humerus.stl"));
        foreach (string id in new[] { Setup.Id, Setup.OtherId })
        {
            string folder = Path.Combine(s.Store, "specimens", id);
            Directory.CreateDirectory(Path.Combine(folder, "display"));
            File.WriteAllText(Path.Combine(folder, "display.glb"), "glb of " + id);
            File.WriteAllText(Path.Combine(folder, "model.json"), "{ \"schema\": 1 }\n");
            File.WriteAllText(Path.Combine(folder, "display", "colour.png"), "png");
        }
        File.WriteAllText(Path.Combine(s.Kept, MapStore.FileName(Setup.Id, "curvature-medium", 10, 16)), "map");
        File.WriteAllText(Path.Combine(s.Kept, MapStore.FileName(Setup.Id, "thickness", 10, 16)), "map");
        File.WriteAllText(Path.Combine(s.Kept, SurfaceStore.FileName(Setup.Id, 10, 48)), "surface");
        File.WriteAllText(Path.Combine(s.Kept, MapStore.FileName(Setup.OtherId, "thickness", 10, 16)), "other map");

        LibraryState library = new();
        library.Folders.Add(new ModelFolder { Path = s.Models, LeaveOut = "draft, old" });
        library.Files.Add(new LibraryFile { File = s.File, Scan = Setup.Id, State = "read", Note = "femur 3.stl: read" });
        library.Files.Add(new LibraryFile { File = s.Other, Scan = Setup.OtherId, State = "read" });
        ScanMarks marks = new();
        ColourCode fracture = marks.Add("fracture", "#ff0000");
        marks.Assign(Setup.Id, fracture.Id, true);
        marks.Rate(Setup.Id, 4);
        marks.Ignore(Setup.Id, true);
        marks.Rate(Setup.OtherId, 2);
        BookmarkList bookmarks = new();
        bookmarks.Add("Femur, head", Setup.Id, new double[] { 0, 0, 0, 1 }, 300, new double[] { 0, 0, 0 });
        bookmarks.Add("Femur, condyles", Setup.Id, new double[] { 0, 0, 0, 1 }, 200, new double[] { 1, 2, 3 });
        bookmarks.Add("Humerus", Setup.OtherId, new double[] { 0, 0, 0, 1 }, 250, new double[] { 0, 0, 0 });
        PersonalEdits edits = new();
        edits.Set(EditSubject.Scan, Setup.Id, PersonalEdits.Note, "From the lab, week 3", "");

        s.Records = new ScanRecords { Library = library, Marks = marks, Bookmarks = bookmarks, Edits = edits };
        s.Places = new ScanPlaces
        {
            Store = s.Store, LibraryFolder = s.Store, MarksFile = Path.Combine(s.Root, "scan-marks.json"), BookmarksFile = Path.Combine(s.Root, "bookmarks.json"),
            EditsFile = Path.Combine(s.Root, PersonalEdits.FileName), KeptFolder = s.Kept, NotesFolder = s.Notes,
        };
        ModelLibrary.Save(s.Store, library);
        marks.Save(s.Places.MarksFile);
        bookmarks.Save(s.Places.BookmarksFile);
        edits.Save(s.Places.EditsFile);
        s.Pack = pack.WithOwnScans(s.Store, SpecimenStore.Read(s.Store));
        return s;
    }

    /// <summary>Every file under a folder, with its text, so that a state can be compared whole.</summary>
    private static SortedDictionary<string, string> Everything(string root) => new(
        Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).ToDictionary(f => Path.GetRelativePath(root, f), File.ReadAllText), StringComparer.Ordinal);

    private static bool Same(SortedDictionary<string, string> a, SortedDictionary<string, string> b) =>
        a.Count == b.Count && a.All(kv => b.TryGetValue(kv.Key, out string? v) && v == kv.Value);

    private static void Renaming(ContentPack pack)
    {
        // ---- Windows' rules for a file's name.
        Check("rename: an ordinary name is allowed", ScanRename.CheckName("Femur from lab 3 (2026).stl") == "" && ScanRename.CheckName("Fémur — gauche.stl") == "");
        Check("rename: an empty name is refused", ScanRename.CheckName("  ").Length > 0);
        Check("rename: < > : \" / \\ | ? * are refused", "<>:\"/\\|?*".All(c => ScanRename.CheckName($"a{c}b.stl").Length > 0));
        Check("rename: characters that cannot be typed are refused", ScanRename.CheckName("a\tb.stl").Length > 0 && ScanRename.CheckName("a\nb.stl").Length > 0);
        Check("rename: a name ending in a space or a full stop is refused", ScanRename.CheckName("femur.").Length > 0 && ScanRename.CheckName("femur ").Length > 0);
        Check("rename: names Windows keeps for devices are refused, with or without an ending, in any capitals",
            new[] { "CON", "con.stl", "Nul.stl", "aux", "PRN.obj", "COM1.stl", "lpt9", "com¹.stl" }.All(n => ScanRename.CheckName(n).Length > 0)
            && ScanRename.CheckName("console.stl") == "" && ScanRename.CheckName("com10.stl") == "");
        Check("rename: a name longer than 255 characters is refused", ScanRename.CheckName(new string('a', 252) + ".stl").Length > 0 && ScanRename.CheckName(new string('a', 251) + ".stl") == "");

        Setup s = Make(pack);
        try
        {
            SortedDictionary<string, string> before = Everything(s.Root);

            // ---- What is refused, before anything moves.
            RenamePlan Try(string name, string id = Setup.Id) => ScanRename.Plan(s.Pack, s.Places, s.Records, id, name);
            Check("rename: a scan of the collection is not renamed (only the person's own)", Try("my humerus", "humerus_l_kontny").Problem.Contains("Only your own scans"));
            Check("rename: an unknown scan is refused", !Try("x", "no_such_scan").Ok);
            Check("rename: a name already in the folder is refused; nothing is written over", Try("taken").Problem.Contains("already a file called"));
            Check("rename: a clash that differs only in capitals is a clash, as on Windows", Try("TAKEN").Problem.Contains("already a file called"));
            Check("rename: the same model's other format clashing beside it is refused too", Try("clash").Problem.Contains("\"clash.obj\" beside it"));
            Check("rename: a file's kind cannot be changed by its ending", Try("femur 4.obj").Problem.Contains("kind cannot be changed"));
            Check("rename: a name with a word the model folder leaves out is refused", Try("femur draft").Problem.Contains("leaves out"));
            Check("rename: a name Windows will not take is refused", Try("femur: left").Problem.Contains("cannot hold") && Try("con").Problem.Contains("keeps for itself"));
            Check("rename: the name it already has is refused", Try("femur 3").Problem.Contains("already its name") && Try("femur 3.stl").Problem.Contains("already its name"));
            Check("rename: a path longer than Windows takes is refused", Try(new string('f', 240)).Problem.Contains("longer than Windows allows"));
            Check("rename: planning moves nothing", Same(before, Everything(s.Root)));

            // ---- The rename.
            RenamePlan plan = Try("Femur from lab 3.stl");
            const string NewId = "femur_l_own_femur_from_lab_3";
            Check("rename: planned with a new id made as an import makes one, the file's ending kept",
                plan.Ok && plan.NewId == NewId && plan.NewName == "Femur from lab 3.stl" && plan.OldName == "femur 3.stl" && plan.File == s.File
                && plan.NewFile == Path.Combine(s.Author, "Femur from lab 3.stl"));
            Check("rename: the plan moves the file, the same model in its other format, the scan's folder, its kept maps and surface",
                plan.Moves.Count == 6 && plan.Moves[0].From == s.File && plan.Moves[1].From == s.Sibling && plan.Moves[2].Folder
                && plan.Moves.Count(m => m.From.StartsWith(s.Kept)) == 3 && plan.Summary.Contains("other formats") && plan.Summary.Contains("bookmarks"));

            string problem = ScanRename.Apply(plan, s.Places, s.Records);
            string newFolder = Path.Combine(s.Store, "specimens", NewId);
            Check("rename: done without a problem", problem == "");
            Check("rename: the file on disk has its new name, and the old name is gone",
                File.Exists(plan.NewFile) && !File.Exists(s.File) && File.ReadAllText(plan.NewFile) == "solid femur\nendsolid femur\n");
            Check("rename: the same model in its other format beside it has the new name too", File.Exists(Path.Combine(s.Author, "Femur from lab 3.obj")) && !File.Exists(s.Sibling));
            Check("rename: other files in the folder are left alone", File.Exists(s.Other) && File.Exists(Path.Combine(s.Author, "taken.stl")) && File.Exists(Path.Combine(s.Author, "clash.obj")));
            Check("rename: the scan's own folder moves with everything in it", Directory.Exists(newFolder) && !Directory.Exists(Path.Combine(s.Store, "specimens", Setup.Id))
                && File.ReadAllText(Path.Combine(newFolder, "display.glb")) == "glb of " + Setup.Id && File.Exists(Path.Combine(newFolder, "display", "colour.png")));
            List<Specimen> records = SpecimenStore.Read(s.Store);
            Specimen? renamed = records.FirstOrDefault(r => r.Id == NewId);
            Check("rename: the scan's record has its new id, name and path; the other record is untouched",
                renamed is { Bone: "femur_l" } && renamed.Provenance.Source == "Your own scan: Femur from lab 3.stl" && renamed.Meshes.Display == $"specimens/{NewId}/display.glb"
                && renamed.Provenance.Licence.StartsWith("For your own use") && records.All(r => r.Id != Setup.Id) && records.Any(r => r.Id == Setup.OtherId && r.Provenance.Source == "Your own scan: humerus.stl"));
            Check("rename: kept maps and the kept surface take the new id; another scan's are untouched",
                File.Exists(Path.Combine(s.Kept, MapStore.FileName(NewId, "curvature-medium", 10, 16))) && File.Exists(Path.Combine(s.Kept, MapStore.FileName(NewId, "thickness", 10, 16)))
                && File.Exists(Path.Combine(s.Kept, SurfaceStore.FileName(NewId, 10, 48))) && !Directory.EnumerateFiles(s.Kept, Setup.Id + ".*").Any()
                && File.Exists(Path.Combine(s.Kept, MapStore.FileName(Setup.OtherId, "thickness", 10, 16))));
            ScanMarks marks = ScanMarks.Load(s.Places.MarksFile, out _);
            Check("rename: the colour code, the rating and being set aside go with it, in hand and in the file",
                s.Records.Marks.RatingOf(NewId) == 4 && s.Records.Marks.IsIgnored(NewId) && s.Records.Marks.CodesOn(NewId).Count == 1 && !s.Records.Marks.Marks(Setup.Id)
                && marks.RatingOf(NewId) == 4 && marks.IsIgnored(NewId) && marks.CodesOn(NewId).Single().Name == "fracture" && marks.RatingOf(Setup.OtherId) == 2);
            BookmarkList bookmarks = BookmarkList.Load(s.Places.BookmarksFile, out _);
            Check("rename: its bookmarks go with it; another scan's stay", bookmarks.Bookmarks.Count(b => b.Scan == NewId) == 2 && bookmarks.Bookmarks.Count(b => b.Scan == Setup.OtherId) == 1
                && s.Records.Bookmarks.Bookmarks.Count(b => b.Scan == NewId) == 2 && bookmarks.Bookmarks.All(b => b.Scan != Setup.Id));
            Check("rename: the person's note on it goes with it", PersonalEdits.Load(s.Places.EditsFile, out _).NoteOf(EditSubject.Scan, NewId) == "From the lab, week 3"
                && s.Records.Edits.NoteOf(EditSubject.Scan, Setup.Id) == "");
            LibraryState library = ModelLibrary.Load(s.Store, out _);
            Check("rename: the model folders' list knows the file by its new name, so it is not read again as a new scan",
                library.Files.Single(f => f.Scan == NewId).File == plan.NewFile && library.Files.Count == 2 && s.Records.Library.Files.Any(f => f.File == plan.NewFile && f.Scan == NewId)
                && ModelLibrary.FindScans(library.Folders[0]).Contains(plan.NewFile));

            // ---- Taken back: everything as it was, to the letter.
            RenamePlan back = ScanRename.PlanBack(plan, s.Records);
            Check("rename: the way back is planned from what was done", back.Ok && back.ScanId == NewId && back.NewId == Setup.Id && back.NewFile == s.File && back.Moves.Count == 6);
            problem = ScanRename.Apply(back, s.Places, s.Records);
            Check("rename: taken back, every file and record is exactly as before", problem == "" && Same(before, Everything(s.Root)));
            Check("rename: taken back, what is in hand names the old id again",
                s.Records.Marks.RatingOf(Setup.Id) == 4 && s.Records.Bookmarks.Bookmarks.Count(b => b.Scan == Setup.Id) == 2 && s.Records.Edits.NoteOf(EditSubject.Scan, Setup.Id).Length > 0
                && s.Records.Library.Files.Any(f => f.File == s.File && f.Scan == Setup.Id));

            // ---- Nothing that has appeared since is ever written over.
            ContentPack Reload() => s.Pack = pack.WithOwnScans(s.Store, SpecimenStore.Read(s.Store));
            plan = Try("Femur from lab 3");
            ScanRename.Apply(plan, s.Places, s.Records);
            Reload();
            File.WriteAllText(s.File, "a new file of the same name, made since");
            Check("rename: not taken back over a file that has appeared since in the old place", ScanRename.PlanBack(plan, s.Records).Problem.Contains("has appeared since"));
            File.Delete(s.File);
            s.Records.Marks.Rate(Setup.Id, 1);
            Check("rename: not taken back once something is marked on the old id", ScanRename.PlanBack(plan, s.Records).Problem.Contains("marked on the scan's old id"));
            s.Records.Marks.Rate(Setup.Id, 0);
            back = ScanRename.PlanBack(plan, s.Records);
            ScanRename.Apply(back, s.Places, s.Records);
            Reload();
            Check("rename: and taken back once the way is clear", Same(before, Everything(s.Root)));

            // ---- Something gets in the way between planning and doing: everything moved is moved back.
            plan = Try("Femur from lab 3");
            File.WriteAllText(Path.Combine(s.Kept, MapStore.FileName(NewId, "thickness", 10, 16)), "made in the meantime");
            problem = ScanRename.Apply(plan, s.Places, s.Records);
            File.Delete(Path.Combine(s.Kept, MapStore.FileName(NewId, "thickness", 10, 16)));
            Check("rename: a clash found while moving stops it, and everything moved goes back", problem.StartsWith("Nothing was renamed") && Same(before, Everything(s.Root))
                && s.Records.Marks.RatingOf(Setup.Id) == 4);

            // ---- A new name that does not change the id: only the file and the name change.
            plan = Try("Femur from the third laboratory");
            Check("rename: a long name makes an id cut short at the usual length", plan.Ok && plan.NewId == "femur_l_own_femur_from_the_third");
            ScanRename.Apply(plan, s.Places, s.Records);
            Reload();
            RenamePlan same = Try("Femur from the third lab, copy", plan.NewId);
            Check("rename: when the id stays the same, only the file and its name move", same.Ok && !same.IdChanges && same.Moves.Count == 2 && !same.Moves.Any(m => m.Folder));
            ScanRename.Apply(same, s.Places, s.Records);
            Reload();
            Check("rename: ...and the record says the new name", SpecimenStore.Read(s.Store).Any(r => r.Id == plan.NewId && r.Provenance.Source == "Your own scan: Femur from the third lab, copy.stl"));
            ScanRename.Apply(ScanRename.PlanBack(same, s.Records), s.Places, s.Records);
            ScanRename.Apply(ScanRename.PlanBack(plan, s.Records), s.Places, s.Records);
            Reload();
            Check("rename: two renames taken back in turn leave everything as it was", Same(before, Everything(s.Root)));

            // ---- A change of capitals only, as Windows allows.
            plan = Try("Femur 3");
            Check("rename: a change of capitals alone is allowed (the same file, not a clash)", plan.Ok && !plan.IdChanges && plan.Moves.Count == 2);
            Check("rename: ...and done", ScanRename.Apply(plan, s.Places, s.Records) == "" && File.Exists(Path.Combine(s.Author, "Femur 3.stl")));
            ScanRename.Apply(ScanRename.PlanBack(plan, s.Records), s.Places, s.Records);
            Reload();

            // ---- The file is no longer there: only the name in the app changes.
            string away = Path.Combine(s.Root, "moved away.stl");
            File.Move(s.File, away);
            plan = Try("Femur from lab 3");
            Check("rename: with its file gone, the scan is renamed in the app only, and the plan says so",
                plan.Ok && plan.File == "" && plan.FileLeftAlone.Contains("no longer where") && plan.Moves.All(m => !m.From.StartsWith(s.Author)) && plan.Summary.Contains("no longer where"));
            File.Move(away, s.File);
            Check("rename: everything is as it was at the end", Same(before, Everything(s.Root)));
        }
        finally
        {
            Directory.Delete(s.Root, recursive: true);
        }
    }
}
