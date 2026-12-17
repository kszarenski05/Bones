// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Bones.Core.Study;

/// <summary>A session saved under a name: every choice of the planner. Ready-made ones come with the collection; the person's own are kept on their computer.</summary>
public sealed class SavedSession
{
    /// <summary>Lower case letters, digits and underscores, unique among the sessions of its file.</summary>
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>One line on what it is for; when empty, the planner describes its choices (<see cref="StudyPlanner.Describe"/>).</summary>
    public string About { get; set; } = "";
    public StudyOptions Options { get; set; } = new();
    /// <summary>Comes with the collection (study-sessions.json), so it can be used and copied but not changed or removed.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool ReadyMade { get; set; }

    public SavedSession Copy() => new() { Id = Id, Name = Name, About = About, Options = Options.Copy(), ReadyMade = ReadyMade };
}

/// <summary>
/// Saved study sessions (S1, L-62): the person's own in
/// your-study-sessions.json in their data folder, with the choices of the
/// last session started (S1's "The same as last time") and their study
/// settings; and the ready-made ones a collection ships in its pack's
/// study-sessions.json. A file of sessions can be passed to a classmate
/// and added from (<see cref="AddFrom"/>).
/// </summary>
public sealed class StudySessionsFile
{
    public const string FileName = "your-study-sessions.json", PackFileName = "study-sessions.json";
    public const int CurrentSchema = 1;
    public const int LongestName = 80, LongestAbout = 200;

    public int Schema { get; set; } = CurrentSchema;
    public List<SavedSession> Sessions { get; set; } = new();
    /// <summary>Exam papers (L-13): the person's own here; ready-made ones in the pack's file.</summary>
    public List<StudyPaper> Papers { get; set; } = new();
    /// <summary>The choices of the last session started; null before the first.</summary>
    public StudyOptions? Last { get; set; }
    /// <summary>Kept only in the person's own file.</summary>
    public StudySettings Settings { get; set; } = new();

    private static readonly Regex IdPattern = new("^[a-z0-9][a-z0-9_]*$");

    /// <summary>
    /// Read a file of sessions. A missing file gives none. A damaged one gives
    /// none and a reason, with the damaged file copied aside (".damaged") so
    /// that it is not lost when the file is next saved.
    /// </summary>
    public static StudySessionsFile Load(string path, out string problem)
    {
        problem = "";
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return new StudySessionsFile();
        try
        {
            StudySessionsFile file = FromText(File.ReadAllText(path));
            return file;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            problem = "The saved study sessions could not be read: " + e.Message;
            try { File.Copy(path, path + ".damaged", overwrite: true); } catch (Exception copy) when (copy is IOException or UnauthorizedAccessException) { }
            return new StudySessionsFile();
        }
    }

    /// <summary>The collection's ready-made sessions, from a pack's folder: none when it has no study-sessions.json; any problem is said.</summary>
    public static List<SavedSession> ReadyMadeIn(string packDirectory, out string problem)
    {
        problem = "";
        string path = Path.Combine(packDirectory, PackFileName);
        if (!File.Exists(path)) return new List<SavedSession>();
        try
        {
            List<SavedSession> sessions = FromText(File.ReadAllText(path)).Sessions;
            foreach (SavedSession session in sessions) session.ReadyMade = true;
            return sessions;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            problem = PackFileName + " could not be read: " + e.Message;
            return new List<SavedSession>();
        }
    }

    /// <summary>The collection's ready-made exam papers, from a pack's folder: none when it has no study-sessions.json; any problem is said.</summary>
    public static List<StudyPaper> ReadyMadePapersIn(string packDirectory, out string problem)
    {
        problem = "";
        string path = Path.Combine(packDirectory, PackFileName);
        if (!File.Exists(path)) return new List<StudyPaper>();
        try
        {
            List<StudyPaper> papers = FromText(File.ReadAllText(path)).Papers;
            foreach (StudyPaper paper in papers) paper.ReadyMade = true;
            return papers;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            problem = PackFileName + " could not be read: " + e.Message;
            return new List<StudyPaper>();
        }
    }

    public static StudySessionsFile FromText(string text)
    {
        StudySessionsFile file = JsonSerializer.Deserialize<StudySessionsFile>(text, StudyOptions.Json) ?? new StudySessionsFile();
        file.Tidy();
        return file;
    }

    public string ToText()
    {
        Tidy();
        return JsonSerializer.Serialize(this, StudyOptions.Json).Replace("\r\n", "\n") + "\n";
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + ".writing";
        File.WriteAllText(temporary, ToText());
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>Put right what a file may hold amiss: sessions with no options, names too long or missing, ids missing or repeated.</summary>
    public void Tidy()
    {
        Sessions = (Sessions ?? new List<SavedSession>()).Where(s => s != null).ToList();
        HashSet<string> ids = new(StringComparer.Ordinal);
        foreach (SavedSession session in Sessions)
        {
            session.Options ??= new StudyOptions();
            session.Options.Tidy();
            session.Name = Shorten((session.Name ?? "").Trim(), LongestName);
            if (session.Name.Length == 0) session.Name = "Study session";
            session.About = Shorten((session.About ?? "").Trim(), LongestAbout);
            string id = IdPattern.IsMatch(session.Id ?? "") ? session.Id! : IdFor(session.Name);
            string unique = id;
            for (int n = 2; !ids.Add(unique); n++) unique = $"{id}_{n}";
            session.Id = unique;
        }
        Papers = (Papers ?? new List<StudyPaper>()).Where(p => p != null).ToList();
        HashSet<string> paperIds = new(StringComparer.Ordinal);
        foreach (StudyPaper paper in Papers)
        {
            paper.Tidy();
            string id = IdPattern.IsMatch(paper.Id ?? "") ? paper.Id! : "paper_" + IdFor(paper.Name);
            string unique = id;
            for (int n = 2; !paperIds.Add(unique); n++) unique = $"{id}_{n}";
            paper.Id = unique;
        }
        Last?.Tidy();
        Settings ??= new StudySettings();
        Settings.Tidy();
    }

    private static string Shorten(string text, int most) => text.Length > most ? text[..most].TrimEnd() : text;

    /// <summary>An id made from a name: lower case, every run of anything but letters and digits one underscore.</summary>
    public static string IdFor(string name)
    {
        string word = StudyKeys.Word(name);
        word = Regex.Replace(word, "[^a-z0-9_]", "");
        return word.Length > 0 && char.IsLetterOrDigit(word[0]) ? word : "session" + (word.Length > 0 ? "_" + word.TrimStart('_') : "");
    }

    /// <summary>A name not yet used among these sessions and the ready-made ones: the name asked for, or it with a number after it.</summary>
    public string NameFor(string wanted, IEnumerable<SavedSession>? readyMade = null)
    {
        wanted = Shorten(wanted.Trim().Length > 0 ? wanted.Trim() : "Study session", LongestName - 4);
        HashSet<string> used = new(Sessions.Select(s => s.Name).Concat(readyMade?.Select(s => s.Name) ?? Enumerable.Empty<string>()), StringComparer.OrdinalIgnoreCase);
        if (!used.Contains(wanted)) return wanted;
        for (int n = 2; ; n++)
            if (!used.Contains($"{wanted} ({n})")) return $"{wanted} ({n})";
    }

    public SavedSession? Find(string id) => Sessions.FirstOrDefault(s => s.Id == id);

    /// <summary>Save choices under a name ("Save these choices as…"): a new session, its name made unique. Returns it.</summary>
    public SavedSession Add(string name, StudyOptions options, string about = "", IEnumerable<SavedSession>? readyMade = null)
    {
        SavedSession session = new() { Name = NameFor(name, readyMade), About = Shorten(about.Trim(), LongestAbout), Options = options.Copy() };
        Sessions.Add(session);
        Tidy();
        return session;
    }

    /// <summary>Change a saved session's choices to these (keeping its name).</summary>
    public bool Replace(string id, StudyOptions options)
    {
        if (Find(id) is not { } session) return false;
        session.Options = options.Copy();
        return true;
    }

    public bool Rename(string id, string name, IEnumerable<SavedSession>? readyMade = null)
    {
        if (Find(id) is not { } session || name.Trim().Length == 0) return false;
        if (string.Equals(session.Name, name.Trim(), StringComparison.Ordinal)) return true;
        session.Name = NameFor(name, readyMade);
        return true;
    }

    public bool Remove(string id) => Sessions.RemoveAll(s => s.Id == id) > 0;

    /// <summary>A copy of a session (a ready-made one too) as one of the person's own, under a new name.</summary>
    public SavedSession Duplicate(SavedSession from, IEnumerable<SavedSession>? readyMade = null) =>
        Add(from.Name, from.Options, from.About, readyMade);

    /// <summary>Move a session up or down the list.</summary>
    public bool Move(string id, int by)
    {
        int at = Sessions.FindIndex(s => s.Id == id);
        if (at < 0) return false;
        int to = Math.Clamp(at + by, 0, Sessions.Count - 1);
        if (to == at) return false;
        SavedSession session = Sessions[at];
        Sessions.RemoveAt(at);
        Sessions.Insert(to, session);
        return true;
    }

    // ---- Exam papers (L-13), kept as saved sessions are.

    public StudyPaper? FindPaper(string id) => Papers.FirstOrDefault(p => p.Id == id);

    /// <summary>A paper's name not yet used among these papers and the ready-made ones.</summary>
    public string PaperNameFor(string wanted, IEnumerable<StudyPaper>? readyMade = null)
    {
        wanted = Shorten(wanted.Trim().Length > 0 ? wanted.Trim() : "Exam paper", StudyPaper.LongestName - 4);
        HashSet<string> used = new(Papers.Select(p => p.Name).Concat(readyMade?.Select(p => p.Name) ?? Enumerable.Empty<string>()), StringComparer.OrdinalIgnoreCase);
        if (!used.Contains(wanted)) return wanted;
        for (int n = 2; ; n++)
            if (!used.Contains($"{wanted} ({n})")) return $"{wanted} ({n})";
    }

    /// <summary>Keep a paper as one of the person's own: a copy, under a name not yet used and an id of its own. Returns it.</summary>
    public StudyPaper AddPaper(StudyPaper paper, IEnumerable<StudyPaper>? readyMade = null)
    {
        StudyPaper copy = paper.Copy();
        copy.ReadyMade = false;
        copy.Id = "";
        copy.Name = PaperNameFor(paper.Name, readyMade);
        Papers.Add(copy);
        Tidy();
        return copy;
    }

    /// <summary>Change a paper of the person's own to this one, keeping its id (Change it…).</summary>
    public bool ReplacePaper(string id, StudyPaper paper, IEnumerable<StudyPaper>? readyMade = null)
    {
        int at = Papers.FindIndex(p => p.Id == id);
        if (at < 0) return false;
        StudyPaper copy = paper.Copy();
        copy.ReadyMade = false;
        copy.Id = id;
        Papers.RemoveAt(at);
        copy.Name = PaperNameFor(copy.Name, readyMade);
        Papers.Insert(at, copy);
        Tidy();
        return true;
    }

    public bool RenamePaper(string id, string name, IEnumerable<StudyPaper>? readyMade = null)
    {
        if (FindPaper(id) is not { } paper || name.Trim().Length == 0) return false;
        if (string.Equals(paper.Name, name.Trim(), StringComparison.Ordinal)) return true;
        paper.Name = "";
        paper.Name = PaperNameFor(name, readyMade);
        return true;
    }

    public bool RemovePaper(string id) => Papers.RemoveAll(p => p.Id == id) > 0;

    /// <summary>A copy of a paper (a ready-made one too: Make a copy of my own) among the person's own, under a new name.</summary>
    public StudyPaper DuplicatePaper(StudyPaper from, IEnumerable<StudyPaper>? readyMade = null) => AddPaper(from, readyMade);

    public bool MovePaper(string id, int by)
    {
        int at = Papers.FindIndex(p => p.Id == id);
        if (at < 0) return false;
        int to = Math.Clamp(at + by, 0, Papers.Count - 1);
        if (to == at) return false;
        StudyPaper paper = Papers[at];
        Papers.RemoveAt(at);
        Papers.Insert(to, paper);
        return true;
    }

    /// <summary>Add what a file brings (L-62): its sessions and papers, each under a name not yet used. Returns how many of each were added.</summary>
    public (int Sessions, int Papers) AddFrom(StudyFile file, IEnumerable<SavedSession>? readySessions = null, IEnumerable<StudyPaper>? readyPapers = null)
    {
        List<SavedSession> sessions = readySessions?.ToList() ?? new List<SavedSession>();
        List<StudyPaper> papers = readyPapers?.ToList() ?? new List<StudyPaper>();
        foreach (SavedSession session in file.Sessions) Add(session.Name, session.Options, session.About, sessions);
        foreach (StudyPaper paper in file.Papers) AddPaper(paper, papers);
        return (file.Sessions.Count, file.Papers.Count);
    }

    /// <summary>Remember the choices of a session being started, for "The same as last time".</summary>
    public void StartedWith(StudyOptions options) => Last = options.Copy();

    /// <summary>Add the sessions of another file (one passed on by a classmate, say), each under a name not yet used. Returns how many were added.</summary>
    public int AddFrom(StudySessionsFile other, IEnumerable<SavedSession>? readyMade = null)
    {
        List<SavedSession> list = readyMade?.ToList() ?? new List<SavedSession>();
        int added = 0;
        foreach (SavedSession session in other.Sessions)
        {
            Add(session.Name, session.Options, session.About, list);
            added++;
        }
        return added;
    }

    /// <summary>
    /// What is wrong with a pack's ready-made sessions, for the pack's checks:
    /// a file that cannot be read; a session with no name, a bad or repeated
    /// id or a repeated name (errors); regions, sets or kinds the pack does not
    /// know, or choices that would ask nothing (warnings). Ready-made sessions
    /// may not name bookmark folders or colour codes, which are the person's own.
    /// </summary>
    public static List<PackIssue> Check(ContentPack pack)
    {
        List<PackIssue> issues = new();
        string path = Path.Combine(pack.Directory, PackFileName);
        if (!File.Exists(path)) return issues;
        StudySessionsFile raw;
        try
        {
            raw = JsonSerializer.Deserialize<StudySessionsFile>(File.ReadAllText(path), StudyOptions.Json) ?? new StudySessionsFile();
        }
        catch (Exception e) when (e is JsonException or IOException or NotSupportedException)
        {
            issues.Add(new PackIssue(IssueSeverity.Error, PackFileName, "Not valid: " + e.Message));
            return issues;
        }
        HashSet<string> ids = new(StringComparer.Ordinal), names = new(StringComparer.OrdinalIgnoreCase);
        foreach (SavedSession? session in raw.Sessions ?? new List<SavedSession>())
        {
            if (session == null) { issues.Add(new PackIssue(IssueSeverity.Error, PackFileName, "An empty session.")); continue; }
            string where = $"{PackFileName}: {(string.IsNullOrEmpty(session.Id) ? "(no id)" : session.Id)}";
            if (!IdPattern.IsMatch(session.Id ?? "")) issues.Add(new PackIssue(IssueSeverity.Error, where, "An id is lower case letters, digits and underscores."));
            else if (!ids.Add(session.Id!)) issues.Add(new PackIssue(IssueSeverity.Error, where, "Two sessions share this id."));
            if (string.IsNullOrWhiteSpace(session.Name)) issues.Add(new PackIssue(IssueSeverity.Error, where, "A session needs a name."));
            else if (!names.Add(session.Name.Trim())) issues.Add(new PackIssue(IssueSeverity.Error, where, "Two sessions share this name."));
            StudyOptions options = session.Options ?? new StudyOptions();
            options.Tidy();
            foreach (string id in options.Regions.Concat(options.LeftOut))
                if (pack.GroupById(id) == null && pack.BoneById(id) == null && !pack.Bones.Any(b => StudyKeys.BoneOf(b) == id))
                    issues.Add(new PackIssue(IssueSeverity.Warning, where, $"No group or bone \"{id}\" in the pack."));
            foreach (string id in options.Sets)
                if (pack.GroupById(id) is not { Parent: "sets" })
                    issues.Add(new PackIssue(IssueSeverity.Warning, where, $"No study set \"{id}\" in the pack."));
            foreach (string id in (options.Kinds ?? new Dictionary<string, KindChoice>()).Keys)
                if (StudyKinds.ById(id) == null) issues.Add(new PackIssue(IssueSeverity.Warning, where, $"A kind of question this version does not know: \"{id}\"."));
            if (options.BookmarkFolders.Count > 0 || options.Codes.Count > 0)
                issues.Add(new PackIssue(IssueSeverity.Warning, where, "Bookmark folders and colour codes are a person's own: a ready-made session cannot name them."));
            if (!StudyKinds.All.Any(k => options.IsOn(k.Id))) issues.Add(new PackIssue(IssueSeverity.Warning, where, "No kind of question is chosen."));
        }
        // Ready-made exam papers (L-13): named once each; a fixed paper's stations on the collection's own scans; two-part stations written.
        HashSet<string> paperIds = new(StringComparer.Ordinal), paperNames = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> specimens = new(pack.Specimens.Select(s => s.Id), StringComparer.Ordinal);
        foreach (StudyPaper? paper in raw.Papers ?? new List<StudyPaper>())
        {
            if (paper == null) { issues.Add(new PackIssue(IssueSeverity.Error, PackFileName, "An empty exam paper.")); continue; }
            string where = $"{PackFileName}: paper {(string.IsNullOrEmpty(paper.Id) ? "(no id)" : paper.Id)}";
            if (!IdPattern.IsMatch(paper.Id ?? "")) issues.Add(new PackIssue(IssueSeverity.Error, where, "An id is lower case letters, digits and underscores."));
            else if (!paperIds.Add(paper.Id!)) issues.Add(new PackIssue(IssueSeverity.Error, where, "Two papers share this id."));
            if (string.IsNullOrWhiteSpace(paper.Name)) issues.Add(new PackIssue(IssueSeverity.Error, where, "A paper needs a name."));
            else if (!paperNames.Add(paper.Name.Trim())) issues.Add(new PackIssue(IssueSeverity.Error, where, "Two papers share this name."));
            if (paper.From is { } from && (from.BookmarkFolders.Count > 0 || from.Codes.Count > 0))
                issues.Add(new PackIssue(IssueSeverity.Warning, where, "Bookmark folders and colour codes are a person's own: a ready-made paper cannot name them."));
            if (paper.Draw == StationDraw.Fixed && (paper.Stations ?? new List<PaperStation>()).Count == 0)
                issues.Add(new PackIssue(IssueSeverity.Warning, where, "A fixed paper with no stations."));
            foreach (PaperStation? station in paper.Stations ?? new List<PaperStation>())
            {
                if (station == null) continue;
                if (!specimens.Contains(station.Scan ?? "")) issues.Add(new PackIssue(IssueSeverity.Warning, where, $"No scan \"{station.Scan}\" in the pack."));
                if (station.Asks != StationAsks.NameTheBone && string.IsNullOrWhiteSpace(station.Mark)) issues.Add(new PackIssue(IssueSeverity.Warning, where, "A station names no mark."));
                if (station.Asks == StationAsks.TwoParts && station.Second is not { IsWritten: true }) issues.Add(new PackIssue(IssueSeverity.Warning, where, "A two-part station's second part is not written."));
            }
        }
        return issues;
    }
}
