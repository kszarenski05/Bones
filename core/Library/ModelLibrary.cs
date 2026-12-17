// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Bones.Core.Import;
using Bones.Core.Import.Sources;

namespace Bones.Core.Library;

/// <summary>A folder on this computer that scans are read from.</summary>
public sealed class ModelFolder
{
    public string Path { get; set; } = "";
    /// <summary>Read the folders inside it as well, however deep.</summary>
    public bool IncludeSubfolders { get; set; } = true;
    /// <summary>The units the files' measurements are in: mm, cm, m or in.</summary>
    public string Units { get; set; } = "mm";
    /// <summary>Files to leave out: words separated by commas; a file whose path holds any of them is not read.</summary>
    public string LeaveOut { get; set; } = "";
    /// <summary>For people building the content: scans from this folder go into the pack that ships, when they are cleared for it.</summary>
    public bool ForPack { get; set; }
    /// <summary>The statement, made once for the folder, that everything in it is a scan of real bone.</summary>
    public bool RealBone { get; set; }
    /// <summary>How the bones in this folder were scanned, for the pack's records.</summary>
    public string Method { get; set; } = "";
}

/// <summary>What became of one file found in a model folder.</summary>
public sealed class LibraryFile
{
    public string File { get; set; } = "";
    public long Size { get; set; }
    /// <summary>When the file was last changed, so that a changed file is read again.</summary>
    public long Modified { get; set; }
    /// <summary>The scan it became, or empty.</summary>
    public string Scan { get; set; } = "";
    /// <summary>"read", "failed" (could not be read) or "removed" (read, then removed by the person: not read again).</summary>
    public string State { get; set; } = "";
    /// <summary>True if the scan went into the pack; false if it is one of the person's own.</summary>
    public bool InPack { get; set; }
    /// <summary>What was recognised, or what went wrong, in a sentence.</summary>
    public string Note { get; set; } = "";
}

/// <summary>The model folders a person has added, and the files read from them so far.</summary>
public sealed class LibraryState
{
    public List<ModelFolder> Folders { get; set; } = new();
    public List<LibraryFile> Files { get; set; } = new();
}

/// <summary>What a file's name and folders say about which bone it is.</summary>
public sealed class BoneGuess
{
    /// <summary>The bone, when the names settle it completely (side included); otherwise empty.</summary>
    public string BoneId { get; init; } = "";
    /// <summary>Text for a bone search that brings up the likely bones, when the names go part of the way.</summary>
    public string Search { get; init; } = "";
    public SpecimenKind Kind { get; init; } = SpecimenKind.Reference;
    /// <summary>The bones it could be, when the names go part of the way: both sides of a paired bone, or every bone of a kind (the seven cervical vertebrae).</summary>
    public IReadOnlyList<string> Candidates { get; init; } = Array.Empty<string>();
    /// <summary>What the names do say it is, in words ("cervical vertebra"); empty when nothing was recognised.</summary>
    public string BoneName { get; init; } = "";
    /// <summary>What was recognised and what is left to settle, in a sentence.</summary>
    public string Note { get; init; } = "";
}

/// <summary>
/// Reads scans from folders on the computer: finds the scan files, works
/// out which bone each is from its name, and turns each into a scan the
/// app can show. Scans read this way are the person's own, kept in a
/// store of their own on their computer, apart from the pack; a folder
/// can instead be marked, by someone building the content, as feeding
/// the pack.
/// </summary>
public static class ModelLibrary
{
    public const string FileName = "library.json";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static LibraryState Load(string storeDirectory, out string problem)
    {
        problem = "";
        string path = System.IO.Path.Combine(storeDirectory, FileName);
        if (storeDirectory.Length == 0 || !File.Exists(path)) return new LibraryState();
        try
        {
            LibraryState state = JsonSerializer.Deserialize<LibraryState>(File.ReadAllText(path), Options) ?? new LibraryState();
            state.Folders.RemoveAll(f => f.Path.Trim().Length == 0);
            return state;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            problem = "The list of model folders could not be read: " + e.Message;
            return new LibraryState();
        }
    }

    public static void Save(string storeDirectory, LibraryState state)
    {
        if (storeDirectory.Length == 0) return;
        Directory.CreateDirectory(storeDirectory);
        string path = System.IO.Path.Combine(storeDirectory, FileName), temporary = path + ".writing";
        File.WriteAllText(temporary, JsonSerializer.Serialize(state, Options).Replace("\r\n", "\n") + "\n");
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>Add a folder to the list. A folder already on it is updated, not added twice. Returns false if the folder does not exist.</summary>
    public static bool AddFolder(LibraryState state, ModelFolder folder)
    {
        if (folder.Path.Trim().Length == 0 || !Directory.Exists(folder.Path)) return false;
        folder.Path = System.IO.Path.GetFullPath(folder.Path).TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar);
        state.Folders.RemoveAll(f => SamePath(f.Path, folder.Path));
        state.Folders.Add(folder);
        return true;
    }

    private static bool SamePath(string a, string b) =>
        string.Equals(System.IO.Path.GetFullPath(a).TrimEnd('\\', '/'), System.IO.Path.GetFullPath(b).TrimEnd('\\', '/'),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    /// <summary>
    /// The scan files in a folder (and the folders inside it, if asked), in
    /// a steady order. Files the folder's "leave out" words match are not
    /// listed, nor are colour images written out beside a model file. Scan
    /// files unpacked from an archive found in the folder are listed too,
    /// whether or not the folders inside it are asked for: the archive was
    /// in the folder, so what it holds is the folder's. Where an unpacked
    /// archive holds one model in several formats (the same name in the
    /// same place), one of them is listed.
    /// </summary>
    public static List<string> FindScans(ModelFolder folder)
    {
        List<string> found = new();
        if (!Directory.Exists(folder.Path)) return found;
        string[] leaveOut = LeaveOutWords(folder);
        EnumerationOptions how = new() { RecurseSubdirectories = folder.IncludeSubfolders, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.System };
        HashSet<string> listed = new(PathComparer);
        void Add(string file)
        {
            if (!ScanReader.SupportedExtensions.Contains(System.IO.Path.GetExtension(file).ToLowerInvariant())) return;
            string relative = System.IO.Path.GetRelativePath(folder.Path, file);
            if (leaveOut.Any(word => relative.Contains(word, StringComparison.OrdinalIgnoreCase))) return;
            // A folder an archive is still being unpacked into is not a whole model yet.
            if (relative.Contains(UnpackingSuffix + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return;
            if (listed.Add(file)) found.Add(file);
        }
        foreach (string file in Directory.EnumerateFiles(folder.Path, "*", how)) Add(file);

        // What the folder's archives were unpacked into.
        EnumerationOptions everyDepth = new() { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.System };
        HashSet<string> setAside = new(PathComparer);
        foreach (string archive in FindArchives(folder))
        {
            string unpacked = UnpackedFolderOf(archive);
            if (!Directory.Exists(unpacked)) continue;
            List<string> inside = Directory.EnumerateFiles(unpacked, "*", everyDepth)
                .Where(f => ScanReader.SupportedExtensions.Contains(System.IO.Path.GetExtension(f).ToLowerInvariant())).ToList();
            // One model in several formats: keep the format that comes first in the reader's list of those it prefers.
            foreach (IGrouping<string, string> same in inside.GroupBy(f => System.IO.Path.ChangeExtension(f, null), PathComparer))
            {
                List<string> byPreference = same.OrderBy(f => Array.IndexOf(ArchiveFormatOrder, System.IO.Path.GetExtension(f).ToLowerInvariant())).ToList();
                foreach (string lesser in byPreference.Skip(1)) setAside.Add(lesser);
            }
            foreach (string file in inside) Add(file);
        }
        found.RemoveAll(setAside.Contains);
        found.Sort(StringComparer.OrdinalIgnoreCase);
        return found;
    }

    /// <summary>Of one model in several formats inside an archive, the one read: a binary glTF first, as the most complete, then the others.</summary>
    private static readonly string[] ArchiveFormatOrder = { ".glb", ".gltf", ".obj", ".ply", ".stl" };

    private static StringComparer PathComparer => OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private static string[] LeaveOutWords(ModelFolder folder) => folder.LeaveOut.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>
    /// The .zip archives in a folder (and the folders inside it, if asked),
    /// in a steady order: models are downloaded as archives. Those the
    /// folder's "leave out" words match are not listed. An archive that
    /// lies inside another archive's unpacked folder is listed too, since a
    /// download unpacked by hand often still has its model in an archive
    /// inside it.
    /// </summary>
    public static List<string> FindArchives(ModelFolder folder)
    {
        List<string> found = new();
        if (!Directory.Exists(folder.Path)) return found;
        string[] leaveOut = LeaveOutWords(folder);
        HashSet<string> seen = new(PathComparer);
        void Add(string file)
        {
            if (!ArchiveExtractor.IsArchive(file)) return;
            string relative = System.IO.Path.GetRelativePath(folder.Path, file);
            if (leaveOut.Any(word => relative.Contains(word, StringComparison.OrdinalIgnoreCase))) return;
            // Nothing is taken from a folder an archive is still being unpacked into.
            if (relative.Contains(UnpackingSuffix + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return;
            if (seen.Add(file)) found.Add(file);
        }
        EnumerationOptions how = new() { RecurseSubdirectories = folder.IncludeSubfolders, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.System };
        foreach (string file in Directory.EnumerateFiles(folder.Path, "*.zip", how)) Add(file);
        EnumerationOptions everyDepth = new() { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.System };
        foreach (string archive in found.ToList())
        {
            string unpacked = UnpackedFolderOf(archive);
            if (!Directory.Exists(unpacked)) continue;
            foreach (string inside in Directory.EnumerateFiles(unpacked, "*.zip", everyDepth)) Add(inside);
        }
        found.Sort(StringComparer.OrdinalIgnoreCase);
        return found;
    }

    /// <summary>Where an archive is unpacked: a folder beside it with its name, as "Extract all" makes in Windows.</summary>
    public static string UnpackedFolderOf(string archive) =>
        System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(archive)) ?? "", System.IO.Path.GetFileNameWithoutExtension(archive));

    /// <summary>What a folder is called while an archive is being unpacked into it; it takes the archive's name once everything is there.</summary>
    public const string UnpackingSuffix = ".unpacking";

    /// <summary>
    /// Unpack the folder's archives, each into a folder beside it with its
    /// name, so that the scan files inside can be read like any others. The
    /// scan readers need files on disk (an OBJ with its materials and
    /// pictures, a glTF with its data file), so a model cannot be read from
    /// inside the archive.
    ///
    /// An archive whose folder is already there is left exactly as it is:
    /// nothing in it is written, written over or brought back, whoever
    /// unpacked it. Models unpacked earlier may have been changed since, or
    /// saved again with their features, and a file the person deleted stays
    /// deleted. Only an archive with no folder yet is unpacked, first into a
    /// folder of another name that takes the archive's name when all of it
    /// is there, so that a half-unpacked folder is never taken for a whole
    /// one.
    ///
    /// An archive that cannot be unpacked, or holds no scan file that can
    /// be read, is recorded as failed with the reason and leaves nothing
    /// behind; the rest carry on, and it is not tried again until it changes
    /// or the folder's failures are forgotten. Returns how many archives
    /// were unpacked or found unpacked, and how many failed this time.
    /// </summary>
    public static (int Unpacked, int Failed) UnpackArchives(LibraryState state, ModelFolder folder, Action<string>? progress = null)
    {
        int unpacked = 0, failed = 0;
        foreach (string archive in FindArchives(folder))
        {
            string name = System.IO.Path.GetFileName(archive);
            LibraryFile? known = state.Files.FirstOrDefault(f => SamePath(f.File, archive));
            string into = UnpackedFolderOf(archive);
            if (Directory.Exists(into))
            {
                // Already unpacked, by the app or by the person: not touched.
                unpacked++;
                if (known != null) state.Files.Remove(known);
                continue;
            }
            long size = 0, modified = 0;
            try
            {
                FileInfo info = new(archive);
                size = info.Length;
                modified = info.LastWriteTimeUtc.Ticks;
            }
            catch (IOException)
            {
            }
            // One that failed and has not changed since is not tried again until asked ("try again").
            if (known is { State: "failed" } && known.Size == size && known.Modified == modified) continue;
            string problem = "", making = into + UnpackingSuffix;
            try
            {
                progress?.Invoke("Unpacking " + name);
                // Left over from a time the app was closed while unpacking: the app's own, and incomplete.
                if (Directory.Exists(making)) Directory.Delete(making, recursive: true);
                ExtractResult result = ArchiveExtractor.Extract(archive, progress, making);
                if (result.ScanFiles.Count == 0)
                {
                    problem = $"{name}: the archive holds no scan file that can be read"
                        + (result.OtherKinds.Count > 0 ? $" (it holds {string.Join(", ", result.OtherKinds.Take(6))})" : "") + ". OBJ, PLY, STL, GLB and glTF files can be read. It was not unpacked.";
                }
                else if (Directory.Exists(into)) problem = $"{name}: a folder with its name appeared while it was being unpacked; that folder was left as it is.";
                else Directory.Move(making, into);
            }
            catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException or NotSupportedException)
            {
                problem = $"{name}: the archive could not be unpacked. {e.Message}";
            }
            if (problem.Length == 0)
            {
                unpacked++;
                if (known != null) state.Files.Remove(known);
                continue;
            }
            try
            {
                if (Directory.Exists(making)) Directory.Delete(making, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
            failed++;
            if (known == null)
            {
                known = new LibraryFile { File = archive };
                state.Files.Add(known);
            }
            known.Size = size;
            known.Modified = modified;
            known.State = "failed";
            known.Scan = "";
            known.Note = problem;
        }
        return (unpacked, failed);
    }

    /// <summary>The files of a folder that have not been dealt with yet: new ones, and ones changed since they were read.</summary>
    public static List<string> Waiting(LibraryState state, ModelFolder folder)
    {
        List<string> waiting = new();
        foreach (string file in FindScans(folder))
        {
            LibraryFile? known = state.Files.FirstOrDefault(f => SamePath(f.File, file));
            if (known == null) { waiting.Add(file); continue; }
            if (known.State == "removed") continue;
            FileInfo info = new(file);
            if (known.Size != info.Length || known.Modified != info.LastWriteTimeUtc.Ticks) waiting.Add(file);
        }
        return waiting;
    }

    /// <summary>Words as PageReading wants them: split at anything that is not a letter or digit, and where a small letter meets a capital.</summary>
    private static string Words(string text)
    {
        StringBuilder words = new();
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (!char.IsLetterOrDigit(c)) { words.Append(' '); continue; }
            if (i > 0 && char.IsUpper(c) && char.IsLower(text[i - 1])) words.Append(' ');
            words.Append(c);
        }
        return words.ToString();
    }

    /// <summary>
    /// Which bone a file is, from its own name and the names of the folders
    /// it sits in below the model folder. In a file's own name a lone "L" or
    /// "R" is read as left or right.
    /// </summary>
    public static BoneGuess Guess(ContentPack pack, string file, string folderRoot)
    {
        string relative = System.IO.Path.GetRelativePath(folderRoot, file);
        string stem = Words(System.IO.Path.GetFileNameWithoutExtension(relative));
        IEnumerable<string> ownWords = stem.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(word => word.ToLowerInvariant() switch
        {
            "l" or "lt" or "lft" => "left",
            "r" or "rt" => "right",
            _ => word,
        });
        List<string> folders = (System.IO.Path.GetDirectoryName(relative) ?? "")
            .Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries).Select(Words).ToList();
        PageReading reading = PageReading.Read(pack, new SourceRecord { Title = string.Join(" ", ownWords), Tags = folders });

        string note = reading.BoneId.Length > 0
            ? "Matched by its name to: " + pack.BoneDisplayName(pack.BoneById(reading.BoneId)!) + "."
            : reading.BoneName.Length > 0
                ? $"Its name fits {reading.BoneName}, but does not settle {(reading.Candidates.Count == 2 ? "left or right" : "which one")}."
                : "No bone was recognised in its name.";
        return new BoneGuess
        {
            BoneId = reading.BoneId, Search = reading.Search, Kind = reading.Kind, Note = note,
            Candidates = reading.BoneId.Length > 0 ? Array.Empty<string>() : reading.Candidates.ToList(), BoneName = reading.BoneName,
        };
    }

    /// <summary>
    /// Read one file from a model folder and make a scan of it. A scan from
    /// a folder that feeds the pack goes into the pack when its bone is
    /// settled, the folder is declared to hold real bone, and the credits
    /// file beside it gives a licence that allows sale and changes; every
    /// other scan becomes one of the person's own, under its bone or under
    /// "unknown". What happened is recorded in the state and returned.
    /// </summary>
    public static LibraryFile Read(ContentPack pack, string packDirectory, string storeDirectory, LibraryState state, ModelFolder folder, string file,
        IImportServices services, Action<string>? progress = null, string boneOverride = "")
    {
        LibraryFile entry = state.Files.FirstOrDefault(f => SamePath(f.File, file)) ?? new LibraryFile { File = file };
        if (!state.Files.Contains(entry)) state.Files.Add(entry);
        try
        {
            FileInfo info = new(file);
            entry.Size = info.Length;
            entry.Modified = info.LastWriteTimeUtc.Ticks;
        }
        catch (IOException)
        {
        }

        BoneGuess guess = Guess(pack, file, folder.Path);
        string boneId = boneOverride.Length > 0 ? boneOverride : guess.BoneId;
        string name = System.IO.Path.GetFileName(file);
        string units = ImportRules.MillimetresPer(folder.Units) > 0 ? folder.Units : "mm";

        // ---- For the pack, when everything the pack asks for is there.
        string whyNotPack = "";
        if (folder.ForPack)
        {
            CreditLine credit = CreditLine.Parse(CreditLine.FindFor(file));
            whyNotPack = WhyNotPack(folder, file, boneId);
            if (whyNotPack.Length == 0)
            {
                ImportRequest forPack = new()
                {
                    ScanFile = file,
                    BoneId = boneId,
                    Kind = SpecimenKind.Reference,
                    Source = credit.Author.Length > 0 ? credit.Author : System.IO.Path.GetFileName(folder.Path),
                    PageUrl = credit.PageUrl,
                    Licence = credit.Licence,
                    LicenceConfirmed = true,
                    RealBoneConfirmed = true,
                    Attribution = credit.Text,
                    Method = folder.Method.Trim().Length > 0 ? folder.Method.Trim() : ImportRules.NotStated,
                    Units = units,
                    PreferUnitsInFile = true,
                    ReviewNote = "Read from a model folder without being looked at scan by scan. " + guess.Note
                        + (guess.Kind != SpecimenKind.Reference ? " Its name suggests it is not a typical adult bone: check what kind of specimen it is." : ""),
                    Origin = "Read from a model folder.",
                    SourceCheck = "Cleared for the pack by the folder's statement that it holds scans of real bone and by the credit line in its credits file; not confirmed scan by scan.",
                };
                ImportOutcome inPack = ImportPipeline.Run(forPack, packDirectory, services, progress);
                if (inPack.Ok)
                {
                    entry.Scan = inPack.SpecimenId;
                    entry.State = "read";
                    entry.InPack = true;
                    entry.Note = $"{name}: put in the pack. {guess.Note}";
                    return entry;
                }
                whyNotPack = inPack.Error;
            }
        }

        // ---- Otherwise one of the person's own.
        ImportRequest own = new()
        {
            ScanFile = file,
            BoneId = boneId,
            Kind = SpecimenKind.Reference,
            Source = "Your own scan: " + name,
            Licence = "For your own use; not part of the collection that comes with the app",
            Units = units,
            PreferUnitsInFile = true,
            ReviewNote = boneId.Length > 0 ? "" : guess.Note,
            Origin = "Read from a model folder on this computer.",
        };
        ImportOutcome outcome = ImportPipeline.Run(own, packDirectory, services, progress, ownStore: storeDirectory);
        if (!outcome.Ok)
        {
            entry.Scan = "";
            entry.State = "failed";
            entry.InPack = false;
            entry.Note = $"{name}: could not be read. {outcome.Error}";
            return entry;
        }
        entry.Scan = outcome.SpecimenId;
        entry.State = "read";
        entry.InPack = false;
        entry.Note = $"{name}: {(boneId.Length > 0 ? guess.Note : guess.Note + " It is under Unknown bones until you assign it.")}"
            + (whyNotPack.Length > 0 ? $" Kept as your own scan, not put in the pack: {whyNotPack}." : "");
        return entry;
    }

    /// <summary>
    /// Why a file from a model folder may not go into the pack, or nothing
    /// if it may: its bone must be settled, the folder declared to hold
    /// real bone, and its credit line must give a licence that allows
    /// sale and changes.
    /// </summary>
    public static string WhyNotPack(ModelFolder folder, string file, string boneId)
    {
        if (!folder.ForPack) return "the folder is not one that feeds the pack";
        if (boneId.Length == 0 || boneId == ContentPack.UnknownBoneId) return "its bone is not settled";
        if (!folder.RealBone) return "the folder has not been declared to hold scans of real bone";
        CreditLine credit = CreditLine.Parse(CreditLine.FindFor(file));
        if (credit.Text.Length == 0 || credit.Licence.Length == 0) return "no credit line with a licence was found for it in a credits file";
        (bool allowed, string licenceMessage) = ImportRules.CheckLicence(credit.Licence, hasWrittenPermission: false);
        return allowed ? "" : licenceMessage;
    }

    /// <summary>The model folder a file was read from, if it is still on the list.</summary>
    public static ModelFolder? FolderOf(LibraryState state, string file) =>
        state.Folders.FirstOrDefault(f => System.IO.Path.GetFullPath(file).StartsWith(
            System.IO.Path.GetFullPath(f.Path).TrimEnd('\\', '/') + System.IO.Path.DirectorySeparatorChar,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal));

    /// <summary>A copy of the state that can be worked on apart from the original.</summary>
    public static LibraryState Copy(LibraryState state) => new()
    {
        Folders = state.Folders.Select(f => new ModelFolder { Path = f.Path, IncludeSubfolders = f.IncludeSubfolders, Units = f.Units, LeaveOut = f.LeaveOut, ForPack = f.ForPack, RealBone = f.RealBone, Method = f.Method }).ToList(),
        Files = state.Files.Select(f => new LibraryFile { File = f.File, Size = f.Size, Modified = f.Modified, Scan = f.Scan, State = f.State, InPack = f.InPack, Note = f.Note }).ToList(),
    };

    /// <summary>File one of the person's own scans under a bone. Returns false if there is no such scan.</summary>
    public static bool Assign(ContentPack pack, string storeDirectory, string scanId, string boneId) =>
        pack.BoneById(boneId) != null && boneId != ContentPack.UnknownBoneId && SpecimenStore.SetBone(storeDirectory, scanId, boneId);

    /// <summary>
    /// Which bone one of the person's scans may be, from the name of the
    /// file it was read from: the file on the list when there is one,
    /// otherwise the file its record names.
    /// </summary>
    public static BoneGuess GuessFor(ContentPack pack, LibraryState state, Specimen scan)
    {
        string file = state.Files.FirstOrDefault(f => f.Scan == scan.Id)?.File ?? "";
        ModelFolder? folder = file.Length > 0 ? FolderOf(state, file) : null;
        if (folder != null) return Guess(pack, file, folder.Path);
        const string own = "Your own scan: ";
        string name = file.Length > 0 ? System.IO.Path.GetFileName(file) : scan.Provenance.Source.StartsWith(own) ? scan.Provenance.Source[own.Length..] : "";
        if (name.Length == 0) return new BoneGuess { Note = "No bone was recognised in its name." };
        string root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "bones-no-folder");
        return Guess(pack, System.IO.Path.Combine(root, name), root);
    }

    /// <summary>
    /// Where one of the person's scans is from, as far as its place on the
    /// disk tells: the folder it sits in directly below its model folder
    /// (scans are kept in a folder for each author), or the model folder
    /// itself for a file that sits directly in it. Empty when the scan did
    /// not come from a model folder that is still on the list.
    /// </summary>
    public static string SourceFolderOf(LibraryState state, string scanId)
    {
        string file = state.Files.FirstOrDefault(f => f.Scan == scanId)?.File ?? "";
        ModelFolder? folder = file.Length > 0 ? FolderOf(state, file) : null;
        if (folder == null) return "";
        string relative = System.IO.Path.GetRelativePath(folder.Path, file);
        string[] parts = relative.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 1 ? parts[0] : System.IO.Path.GetFileName(System.IO.Path.GetFullPath(folder.Path).TrimEnd('\\', '/'));
    }

    /// <summary>The file one of the person's scans was read from, if the list still knows it and the file is still there.</summary>
    public static string OriginalOf(LibraryState state, string scanId) =>
        state.Files.FirstOrDefault(f => f.Scan == scanId && f.File.Length > 0 && File.Exists(f.File))?.File ?? "";

    /// <summary>
    /// Delete, for good, the file a scan was read from. Only a file that
    /// was read from a model folder still on the list is ever deleted, and
    /// only that one file. The list forgets it. Returns the file deleted,
    /// or empty with the reason nothing was deleted.
    /// </summary>
    public static string DeleteOriginal(LibraryState state, string scanId, out string problem)
    {
        problem = "";
        LibraryFile? entry = state.Files.FirstOrDefault(f => f.Scan == scanId && f.File.Length > 0);
        if (entry == null)
        {
            problem = "The file this scan was read from is not known.";
            return "";
        }
        if (FolderOf(state, entry.File) == null)
        {
            problem = "The file is not in one of your model folders, so it was left alone: " + entry.File;
            return "";
        }
        try
        {
            if (File.Exists(entry.File)) File.Delete(entry.File);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            problem = "The file could not be deleted: " + e.Message;
            return "";
        }
        state.Files.Remove(entry);
        return entry.File;
    }

    /// <summary>The person removed a scan that came from a model folder: remember it, so the file is not read again.</summary>
    public static bool MarkRemoved(LibraryState state, string scanId)
    {
        bool any = false;
        foreach (LibraryFile file in state.Files.Where(f => f.Scan == scanId && f.State == "read"))
        {
            file.State = "removed";
            file.Note = System.IO.Path.GetFileName(file.File) + ": read, then removed by you. It is not read again unless you press \"Try those again\".";
            any = true;
        }
        return any;
    }

    /// <summary>Forget what is known of a folder's files that were removed or failed, so that they are tried again.</summary>
    public static int TryAgain(LibraryState state, ModelFolder folder)
    {
        string root = System.IO.Path.GetFullPath(folder.Path).TrimEnd('\\', '/') + System.IO.Path.DirectorySeparatorChar;
        return state.Files.RemoveAll(f => f.State is "removed" or "failed"
            && System.IO.Path.GetFullPath(f.File).StartsWith(root, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal));
    }
}
