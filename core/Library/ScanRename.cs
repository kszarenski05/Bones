// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bones.Core.Import;

namespace Bones.Core.Library;

/// <summary>Where everything that names one of a person's own scans is kept on their computer.</summary>
public sealed class ScanPlaces
{
    /// <summary>The person's own scans: their records (specimens.json) and a folder for each under specimens/.</summary>
    public string Store { get; init; } = "";
    /// <summary>The folder the list of model folders (library.json) is kept in; the store, as the app keeps it.</summary>
    public string LibraryFolder { get; init; } = "";
    /// <summary>The colour codes, ratings and the scans set aside.</summary>
    public string MarksFile { get; init; } = "";
    public string BookmarksFile { get; init; } = "";
    /// <summary>The person's own names, titles and notes.</summary>
    public string EditsFile { get; init; } = "";
    /// <summary>Maps and surfaces kept on the computer, each file named by its scan's id.</summary>
    public string KeptFolder { get; init; } = "";
    /// <summary>A student's own features on the collection's scans, one file for each scan named by its id.</summary>
    public string NotesFolder { get; init; } = "";
}

/// <summary>What the app holds in hand that names scans: changed in place by a rename, then saved.</summary>
public sealed class ScanRecords
{
    public LibraryState Library { get; init; } = new();
    public ScanMarks Marks { get; init; } = new();
    public BookmarkList Bookmarks { get; init; } = new();
    public PersonalEdits Edits { get; init; } = new();
}

/// <summary>A file or folder to be moved by a rename, and back by taking it back.</summary>
public sealed record RenameMove(string From, string To, bool Folder = false);

/// <summary>
/// A rename worked out and checked, ready to be done: the scan's new name
/// and id, and every file and folder that moves. Nothing has changed yet.
/// </summary>
public sealed class RenamePlan
{
    public string ScanId { get; init; } = "";
    /// <summary>The scan's id after the rename; the same as before when the new name does not change it.</summary>
    public string NewId { get; init; } = "";
    /// <summary>The name the scan was known by: its file's name, as in "Your own scan: femur 3.stl".</summary>
    public string OldName { get; init; } = "";
    public string NewName { get; init; } = "";
    /// <summary>The file it was read from, when that is renamed too; empty when the file is left alone.</summary>
    public string File { get; init; } = "";
    public string NewFile { get; init; } = "";
    /// <summary>Why the file on disk is left alone, when it is; empty when it is renamed (or there is no file).</summary>
    public string FileLeftAlone { get; init; } = "";
    /// <summary>Everything that moves on disk, in the order it moves.</summary>
    public IReadOnlyList<RenameMove> Moves { get; init; } = Array.Empty<RenameMove>();
    /// <summary>Why the rename cannot be done; empty when it can.</summary>
    public string Problem { get; init; } = "";
    public bool Ok => Problem.Length == 0;
    public bool IdChanges => NewId != ScanId;

    /// <summary>What will happen, in a sentence or two.</summary>
    public string Summary => !Ok ? Problem
        : $"\"{OldName}\" becomes \"{NewName}\"."
          + (File.Length > 0 ? $" Its file is renamed on disk{(Moves.Count(m => !m.Folder && Path.GetDirectoryName(m.From) == Path.GetDirectoryName(File)) > 1 ? ", with the same model in its other formats beside it" : "")}." : "")
          + (FileLeftAlone.Length > 0 ? " " + FileLeftAlone : "")
          + (IdChanges ? " Its bookmarks, rating, colour codes, notes and kept maps go with it." : "");
}

/// <summary>
/// Renames one of a person's own scans: the file it was read from, on
/// disk, and everything on their computer that names the scan, all in one
/// step that can be taken back. Scans of the collection are never renamed
/// (their files are named by their records). Windows' rules for file names
/// and every clash are checked before anything moves; nothing is ever
/// written over; if any part fails, whatever had moved is moved back.
/// </summary>
public static class ScanRename
{
    /// <summary>What a person's own scan's record says it is from, before the file's name.</summary>
    public const string OwnPrefix = "Your own scan: ";

    /// <summary>The longest whole path Windows takes without its long-path setting.</summary>
    public const int LongestPath = 259;

    private static readonly string[] Reserved =
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM¹", "COM²", "COM³",
        "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT¹", "LPT²", "LPT³",
    };

    private const string NotAllowed = "<>:\"/\\|?*";

    /// <summary>
    /// Why a name cannot be a file's name on Windows, or empty when it can:
    /// none of &lt; &gt; : " / \ | ? *, no characters that cannot be typed,
    /// not ending in a space or a full stop, not one of the names Windows
    /// keeps for devices (CON, NUL, COM1 and the like, with or without an
    /// ending), at most 255 characters.
    /// </summary>
    public static string CheckName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "A name is needed.";
        if (name.Any(c => c < ' ' || c == '\u007f')) return "A file's name cannot hold characters that cannot be typed, such as a line break.";
        if (name.IndexOfAny(NotAllowed.ToCharArray()) >= 0) return "A file's name cannot hold any of  < > : \" / \\ | ? *";
        if (name.EndsWith(' ') || name.EndsWith('.')) return "A file's name cannot end with a space or a full stop.";
        if (name.StartsWith(' ')) return "A file's name should not begin with a space.";
        string stem = name.Split('.')[0].TrimEnd(' ');
        if (Reserved.Any(r => r.Equals(stem, StringComparison.OrdinalIgnoreCase))) return $"\"{stem}\" is a name Windows keeps for itself; choose another.";
        if (name.Length > 255) return $"That name is {name.Length} characters long; a file's name can have at most 255.";
        return "";
    }

    private static bool OnWindows => OperatingSystem.IsWindows();

    private static StringComparison PathCase => OnWindows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>
    /// Is there a file or folder at a path, as Windows would see it (whose
    /// names differ only in capitals are the same)? A different path that
    /// is the same apart from capitals (a rename that only changes capitals)
    /// is not a clash with itself.
    /// </summary>
    private static bool Taken(string path, string? except = null)
    {
        string folder = Path.GetDirectoryName(path) ?? "";
        string name = Path.GetFileName(path);
        if (!Directory.Exists(folder)) return false;
        foreach (string entry in Directory.EnumerateFileSystemEntries(folder))
        {
            if (!Path.GetFileName(entry).Equals(name, StringComparison.OrdinalIgnoreCase)) continue;
            if (except != null && entry.Equals(except, PathCase)) continue;
            return true;
        }
        return false;
    }

    private static string Safe(string text) => new(text.Select(c => char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_' ? c : '_').ToArray());

    /// <summary>Every id that something on the computer still names: the scans, and anything left behind by scans since removed.</summary>
    private static HashSet<string> IdsInUse(ContentPack pack, ScanPlaces places, ScanRecords records)
    {
        HashSet<string> used = new(pack.Specimens.Select(s => s.Id));
        if (places.Store.Length > 0)
        {
            try { used.UnionWith(SpecimenStore.Read(places.Store).Select(s => s.Id)); }
            catch (Exception e) when (e is IOException or System.Text.Json.JsonException) { }
            string folders = Path.Combine(places.Store, "specimens");
            if (Directory.Exists(folders)) used.UnionWith(Directory.EnumerateDirectories(folders).Select(Path.GetFileName).OfType<string>());
        }
        if (places.KeptFolder.Length > 0 && Directory.Exists(places.KeptFolder))
            used.UnionWith(Directory.EnumerateFiles(places.KeptFolder).Select(f => Path.GetFileName(f).Split('.')[0]));
        if (places.NotesFolder.Length > 0 && Directory.Exists(places.NotesFolder))
            used.UnionWith(Directory.EnumerateFiles(places.NotesFolder, "*.json").Select(Path.GetFileNameWithoutExtension).OfType<string>());
        used.UnionWith(records.Marks.Scans.Keys);
        used.UnionWith(records.Marks.Ratings.Keys);
        used.UnionWith(records.Marks.Ignored);
        used.UnionWith(records.Bookmarks.Bookmarks.Select(b => b.Scan));
        used.UnionWith(records.Edits.Scans.Keys);
        used.UnionWith(records.Library.Files.Select(f => f.Scan).Where(s => s.Length > 0));
        return used;
    }

    /// <summary>The name a person's own scan goes by: its file's name, from its record.</summary>
    public static string NameOf(Specimen scan) =>
        scan.Provenance.Source.StartsWith(OwnPrefix) ? scan.Provenance.Source[OwnPrefix.Length..] : scan.Provenance.Source;

    /// <summary>
    /// Work out and check a rename of one of the person's own scans to a
    /// new name (with or without its file's ending; the ending is kept).
    /// Nothing changes.
    /// </summary>
    public static RenamePlan Plan(ContentPack pack, ScanPlaces places, ScanRecords records, string scanId, string newName)
    {
        RenamePlan Refuse(string why) => new() { ScanId = scanId, NewId = scanId, Problem = why };

        Specimen? scan = pack.Specimens.FirstOrDefault(s => s.Id == scanId);
        if (scan == null) return Refuse("There is no such scan.");
        if (!pack.IsOwn(scan))
            return Refuse("Only your own scans can be renamed. The collection's scans keep the names their records give them; a name of your own can be shown in place of one instead.");

        string oldName = NameOf(scan);
        LibraryFile? entry = records.Library.Files.FirstOrDefault(f => f.Scan == scanId && f.File.Length > 0);
        string file = entry?.File ?? "";
        string extension = Path.GetExtension(file.Length > 0 ? file : oldName);

        // What the person typed, with the file's ending added unless they typed it.
        string typed = (newName ?? "").Trim();
        string typedEnding = Path.GetExtension(typed);
        if (typedEnding.Length > 0 && typedEnding.Equals(extension, StringComparison.OrdinalIgnoreCase)) typed = typed[..^typedEnding.Length].TrimEnd();
        else if (typedEnding.Length > 0 && ScanReader.SupportedExtensions.Contains(typedEnding.ToLowerInvariant()))
            return Refuse($"A file's kind cannot be changed by renaming it: it stays a {extension} file. Leave the ending off, or keep {extension}.");
        string wanted = typed + extension;
        string bad = CheckName(wanted);
        if (bad.Length > 0) return Refuse(bad);
        if (wanted == oldName) return Refuse("That is already its name.");

        // The file on disk is renamed when it is known, still there, and in one of the person's model folders.
        string newFile = "", leftAlone = "";
        List<RenameMove> moves = new();
        if (file.Length > 0 && System.IO.File.Exists(file))
        {
            ModelFolder? folder = ModelLibrary.FolderOf(records.Library, file);
            if (folder == null) leftAlone = "Its file is not in one of your model folders now, so the file itself is left as it is.";
            else
            {
                newFile = Path.Combine(Path.GetDirectoryName(file) ?? "", wanted);
                string relative = Path.GetRelativePath(folder.Path, newFile);
                string? word = folder.LeaveOut.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .FirstOrDefault(w => relative.Contains(w, StringComparison.OrdinalIgnoreCase));
                if (word != null) return Refuse($"The name holds \"{word}\", one of the words its model folder leaves out, so the file would no longer be read.");
                if (Path.GetFullPath(newFile).Length > LongestPath) return Refuse($"With that name the file's whole path would be longer than Windows allows ({LongestPath} characters). Choose a shorter name.");
                if (Taken(newFile, except: file)) return Refuse($"There is already a file called \"{wanted}\" in that folder. Nothing is ever written over: choose another name.");
                moves.Add(new RenameMove(file, newFile));

                // The same model in other formats beside it, set aside when the folder is read, goes with it,
                // so that it is not read as a new scan once the names no longer match.
                string stem = Path.GetFileNameWithoutExtension(file), place = Path.GetDirectoryName(file) ?? "";
                foreach (string sibling in Directory.EnumerateFiles(place))
                {
                    if (sibling.Equals(file, StringComparison.Ordinal)) continue;
                    if (!Path.GetFileNameWithoutExtension(sibling).Equals(stem, PathCase)) continue;
                    if (!ScanReader.SupportedExtensions.Contains(Path.GetExtension(sibling).ToLowerInvariant())) continue;
                    if (records.Library.Files.Any(f => f.File.Equals(sibling, PathCase))) continue;
                    string to = Path.Combine(place, typed + Path.GetExtension(sibling));
                    if (Taken(to, except: sibling)) return Refuse($"There is already a file called \"{Path.GetFileName(to)}\" beside it. Nothing is ever written over: choose another name.");
                    moves.Add(new RenameMove(sibling, to));
                }
            }
        }
        else if (file.Length > 0) leftAlone = "Its file is no longer where it was read from, so only its name in the app changes.";

        // A new id, made as an import makes one, free of everything on the computer that names a scan.
        HashSet<string> used = IdsInUse(pack, places, records);
        used.Remove(scanId);
        string boneId = scan.Bone.Length > 0 ? scan.Bone : ContentPack.UnknownBoneId;
        string newId = ImportRules.MakeSpecimenId(boneId, "own " + typed, used);
        if (newId != scanId)
        {
            string fromFolder = Path.Combine(places.Store, "specimens", scanId), toFolder = Path.Combine(places.Store, "specimens", newId);
            if (Directory.Exists(fromFolder))
            {
                if (Taken(toFolder)) return Refuse("A folder for the new name is already among your scans. Nothing is ever written over: choose another name.");
                moves.Add(new RenameMove(fromFolder, toFolder, Folder: true));
            }
            if (places.KeptFolder.Length > 0 && Directory.Exists(places.KeptFolder))
            {
                string prefix = Safe(scanId) + ".";
                foreach (string kept in Directory.EnumerateFiles(places.KeptFolder).Where(f => Path.GetFileName(f).StartsWith(prefix, StringComparison.Ordinal)).OrderBy(f => f, StringComparer.Ordinal))
                {
                    string to = Path.Combine(places.KeptFolder, Safe(newId) + "." + Path.GetFileName(kept)[prefix.Length..]);
                    if (Taken(to)) return Refuse("A kept map for the new name is already on the computer. Nothing is ever written over: choose another name.");
                    moves.Add(new RenameMove(kept, to));
                }
            }
            string notes = places.NotesFolder.Length > 0 ? Path.Combine(places.NotesFolder, scanId + ".json") : "";
            if (notes.Length > 0 && System.IO.File.Exists(notes))
            {
                string to = Path.Combine(places.NotesFolder, newId + ".json");
                if (Taken(to)) return Refuse("Notes for the new name are already on the computer. Nothing is ever written over: choose another name.");
                moves.Add(new RenameMove(notes, to));
            }
        }

        return new RenamePlan
        {
            ScanId = scanId, NewId = newId, OldName = oldName, NewName = wanted,
            File = newFile.Length > 0 ? file : "", NewFile = newFile, FileLeftAlone = leftAlone, Moves = moves,
        };
    }

    /// <summary>
    /// The way back from a rename that was done: the same moves the other
    /// way, checked again (nothing that has appeared since in the old
    /// places is written over). Nothing changes.
    /// </summary>
    public static RenamePlan PlanBack(RenamePlan done, ScanRecords records)
    {
        RenamePlan Refuse(string why) => new() { ScanId = done.NewId, NewId = done.NewId, Problem = why };
        foreach (RenameMove move in done.Moves)
        {
            bool there = move.Folder ? Directory.Exists(move.To) : System.IO.File.Exists(move.To);
            if (!there) return Refuse($"\"{Path.GetFileName(move.To)}\" is no longer where the rename put it, so the rename cannot be taken back.");
            if (Taken(move.From, except: move.To)) return Refuse($"Something called \"{Path.GetFileName(move.From)}\" has appeared since in its old place. Nothing is ever written over, so the rename is left as it is.");
        }
        if (done.IdChanges && (records.Marks.Marks(done.ScanId) || records.Bookmarks.Bookmarks.Any(b => b.Scan == done.ScanId) || records.Edits.Scans.ContainsKey(done.ScanId)))
            return Refuse("Something has been marked on the scan's old id since, so the rename is left as it is.");
        return new RenamePlan
        {
            ScanId = done.NewId, NewId = done.ScanId, OldName = done.NewName, NewName = done.OldName,
            File = done.NewFile, NewFile = done.File, FileLeftAlone = done.FileLeftAlone,
            Moves = done.Moves.Reverse().Select(m => new RenameMove(m.To, m.From, m.Folder)).ToList(),
        };
    }

    /// <summary>
    /// Do a rename that was planned: the files and folders move, the scan's
    /// record takes its new id and name, and everything in hand that names
    /// it (the model folders' list, colour codes, ratings, the scans set
    /// aside, bookmarks, the person's own text) is brought along and saved.
    /// If any part fails, whatever had changed is put back as it was and
    /// the reason is returned. Returns empty when it was done.
    /// </summary>
    public static string Apply(RenamePlan plan, ScanPlaces places, ScanRecords records)
    {
        if (!plan.Ok) return plan.Problem;
        List<RenameMove> moved = new();
        void MoveBack()
        {
            foreach (RenameMove move in Enumerable.Reverse(moved))
            {
                try
                {
                    if (move.Folder) Directory.Move(move.To, move.From);
                    else System.IO.File.Move(move.To, move.From, overwrite: false);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        }

        // ---- Files and folders, one at a time; each checked again just before it moves.
        foreach (RenameMove move in plan.Moves)
        {
            try
            {
                bool there = move.Folder ? Directory.Exists(move.From) : System.IO.File.Exists(move.From);
                if (!there) throw new IOException($"\"{Path.GetFileName(move.From)}\" is no longer there.");
                if (Taken(move.To, except: move.From)) throw new IOException($"\"{Path.GetFileName(move.To)}\" is already there.");
                if (move.Folder) Directory.Move(move.From, move.To);
                else System.IO.File.Move(move.From, move.To, overwrite: false);
                moved.Add(move);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                MoveBack();
                return "Nothing was renamed: " + e.Message;
            }
        }

        // ---- The scan's own record.
        string recordsPath = Path.Combine(places.Store, SpecimenStore.FileName);
        string? recordsBefore = System.IO.File.Exists(recordsPath) ? System.IO.File.ReadAllText(recordsPath) : null;
        try
        {
            if (!SpecimenStore.Rename(places.Store, plan.ScanId, plan.NewId, OwnPrefix + plan.NewName))
                throw new IOException("its record could not be found among your scans.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException)
        {
            MoveBack();
            return "Nothing was renamed: " + e.Message;
        }

        // ---- What the app holds that names it.
        string libraryBefore = Snapshot(records.Library);
        string marksBefore = Snapshot(records.Marks);
        string bookmarksBefore = records.Bookmarks.ToText();
        string editsBefore = records.Edits.ToText();
        bool ok = records.Marks.RenameScan(plan.ScanId, plan.NewId) && records.Edits.RenameScan(plan.ScanId, plan.NewId);
        records.Bookmarks.RenameScan(plan.ScanId, plan.NewId);
        foreach (LibraryFile entry in records.Library.Files.Where(f => f.Scan == plan.ScanId))
        {
            entry.Scan = plan.NewId;
            if (plan.NewFile.Length > 0 && entry.File.Equals(plan.File, StringComparison.Ordinal)) entry.File = plan.NewFile;
        }
        try
        {
            if (!ok) throw new IOException("something is already marked on the new id.");
            if (places.LibraryFolder.Length > 0) ModelLibrary.Save(places.LibraryFolder, records.Library);
            if (places.MarksFile.Length > 0) records.Marks.Save(places.MarksFile);
            if (places.BookmarksFile.Length > 0) records.Bookmarks.Save(places.BookmarksFile);
            if (places.EditsFile.Length > 0) records.Edits.Save(places.EditsFile);
            return "";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Everything back as it was, in hand and on disk.
            Restore(records.Library, libraryBefore);
            Restore(records.Marks, marksBefore);
            records.Bookmarks.Restore(bookmarksBefore);
            PersonalEdits editsAsBefore = PersonalEdits.FromText(editsBefore);
            records.Edits.Scans = editsAsBefore.Scans;
            try
            {
                if (recordsBefore != null) System.IO.File.WriteAllText(recordsPath, recordsBefore);
                if (places.LibraryFolder.Length > 0) ModelLibrary.Save(places.LibraryFolder, records.Library);
                if (places.MarksFile.Length > 0) records.Marks.Save(places.MarksFile);
                if (places.BookmarksFile.Length > 0) records.Bookmarks.Save(places.BookmarksFile);
                if (places.EditsFile.Length > 0) records.Edits.Save(places.EditsFile);
            }
            catch (Exception again) when (again is IOException or UnauthorizedAccessException) { }
            MoveBack();
            return "Nothing was renamed: " + e.Message;
        }
    }

    private static readonly System.Text.Json.JsonSerializerOptions CopyOptions = new() { IncludeFields = false };

    private static string Snapshot<T>(T value) => System.Text.Json.JsonSerializer.Serialize(value, CopyOptions);

    private static void Restore(LibraryState state, string text)
    {
        LibraryState before = System.Text.Json.JsonSerializer.Deserialize<LibraryState>(text, CopyOptions) ?? new LibraryState();
        state.Folders = before.Folders;
        state.Files = before.Files;
    }

    private static void Restore(ScanMarks marks, string text)
    {
        ScanMarks before = System.Text.Json.JsonSerializer.Deserialize<ScanMarks>(text, CopyOptions) ?? new ScanMarks();
        marks.Sources = before.Sources;
        marks.Codes = before.Codes;
        marks.Scans = before.Scans;
        marks.Ratings = before.Ratings;
        marks.Ignored = before.Ignored;
    }
}
