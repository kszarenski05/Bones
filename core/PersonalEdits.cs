// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bones.Core;

/// <summary>What a person's own text is written over: a scan, or a bone (all its scans).</summary>
public enum EditSubject { Scan, Bone }

/// <summary>One piece of text a person has changed, with what it was before.</summary>
public sealed class TextChange
{
    /// <summary>The person's text, shown in place of the original.</summary>
    public string Text { get; set; } = "";
    /// <summary>
    /// The text that was shown before the person changed it, as it stood
    /// when they last changed it: what "Put back the original" gives back,
    /// and a way to tell that the collection's own text has changed since.
    /// Empty for a note, which has no original.
    /// </summary>
    public string Original { get; set; } = "";
    /// <summary>When it was last changed, as a date and time in UTC ("2026-12-01T07:15:00Z").</summary>
    public string Changed { get; set; } = "";
}

/// <summary>A scan's or a bone's pieces of text that a person has changed, by the name of each piece.</summary>
public sealed class EditedThing
{
    public Dictionary<string, TextChange> Fields { get; set; } = new();
}

/// <summary>
/// A person's own text over the collection's: the name of a bone, the
/// title and the details of a scan, and free-form notes on a scan or a
/// bone. The scans that ship are never written from a student's computer,
/// so what a person changes is kept here, in their own data folder, and
/// shown in place of the shipped text on their computer only. Each change
/// keeps the original, so that it can be put back at any time, piece by
/// piece; a bone's standard name is never lost (the study mode's answers
/// and the searches keep using it). Changes can be taken back and put
/// back again, as features can.
/// </summary>
public sealed class PersonalEdits
{
    public const string FileName = "your-edits.json";

    /// <summary>A scan's title: the line that names it (the bone's name, unless the person has given the scan one of its own).</summary>
    public const string Title = "title";
    /// <summary>A scan's details: the lines under its title (kind of specimen, source, anything awaiting review).</summary>
    public const string Details = "details";
    /// <summary>A free-form note of any length on a scan or a bone. It has no original: putting it back clears it.</summary>
    public const string Note = "note";
    /// <summary>A bone's name as shown to this person, side included ("Humerus (left)").</summary>
    public const string Name = "name";

    /// <summary>The longest name or title, in characters.</summary>
    public const int LongestName = 200;
    /// <summary>The longest details, in characters.</summary>
    public const int LongestDetails = 4000;
    /// <summary>The longest note, in characters (about forty pages of text).</summary>
    public const int LongestNote = 100_000;

    public int Schema { get; set; } = 1;
    /// <summary>Scan id to what the person has changed on it.</summary>
    public Dictionary<string, EditedThing> Scans { get; set; } = new();
    /// <summary>Bone id to what the person has changed on it.</summary>
    public Dictionary<string, EditedThing> Bones { get; set; } = new();

    private readonly EditHistory _history = new();

    /// <summary>The pieces of text that can be changed on a scan or a bone, in the order a screen lists them.</summary>
    public static IReadOnlyList<string> FieldsOf(EditSubject subject) => subject == EditSubject.Scan
        ? new[] { Title, Details, Note }
        : new[] { Name, Note };

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    // ---- Reading what is shown ---------------------------------------------------

    private Dictionary<string, EditedThing> Of(EditSubject subject) => subject == EditSubject.Scan ? Scans : Bones;

    /// <summary>The person's change to one piece of text, or null if they have not changed it.</summary>
    public TextChange? EditOf(EditSubject subject, string id, string field) =>
        Of(subject).TryGetValue(id, out EditedThing? thing) && thing.Fields.TryGetValue(field, out TextChange? edit) ? edit : null;

    public bool IsEdited(EditSubject subject, string id, string field) => EditOf(subject, id, field) != null;

    /// <summary>What to show for a piece of text: the person's own, if they have changed it, otherwise the original given.</summary>
    public string Show(EditSubject subject, string id, string field, string original) =>
        EditOf(subject, id, field) is { } edit ? edit.Text : original;

    /// <summary>A free-form note on a scan or a bone; empty if there is none.</summary>
    public string NoteOf(EditSubject subject, string id) => EditOf(subject, id, Note)?.Text ?? "";

    /// <summary>
    /// Has the collection's own text changed since the person changed it?
    /// (A newer version of the collection may correct a record.) Give the
    /// original as it is now. False when the piece is not changed, and for
    /// notes, which have no original.
    /// </summary>
    public bool OriginalChangedSince(EditSubject subject, string id, string field, string originalNow) =>
        field != Note && EditOf(subject, id, field) is { } edit && edit.Original != Clean(field, originalNow);

    /// <summary>Every piece of text the person has written on a scan or a bone, one after another, for the searches.</summary>
    public string SearchText(EditSubject subject, string id) =>
        Of(subject).TryGetValue(id, out EditedThing? thing) ? string.Join("\n", FieldsOf(subject).Where(thing.Fields.ContainsKey).Select(f => thing.Fields[f].Text)) : "";

    /// <summary>The bones the person has named for themselves, bone id to the name they gave.</summary>
    public IReadOnlyDictionary<string, string> BoneNames() =>
        Bones.Where(b => b.Value.Fields.TryGetValue(Name, out TextChange? e) && e.Text.Length > 0).ToDictionary(b => b.Key, b => b.Value.Fields[Name].Text);

    /// <summary>How many pieces of text the person has changed or written, in all.</summary>
    [JsonIgnore] public int Count => Scans.Values.Concat(Bones.Values).Sum(t => t.Fields.Count);

    // ---- Changing -------------------------------------------------------------------

    /// <summary>
    /// The text as it is kept: line ends made plain; a name, title or
    /// details without spaces at either end; a name or title on one line.
    /// </summary>
    public static string Clean(string field, string? text)
    {
        string plain = (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
        if (field is Name or Title) plain = string.Join(" ", plain.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
        return field == Note ? plain.TrimEnd() : plain.Trim();
    }

    private static int LongestOf(string field) => field switch { Name or Title => LongestName, Details => LongestDetails, _ => LongestNote };

    /// <summary>
    /// Change a piece of text. Give the original as it is shown now (empty
    /// for a note). Text the same as the original puts the original back;
    /// an empty note clears the note. Returns why nothing was changed, or
    /// empty if it was changed (or there was nothing to change).
    /// </summary>
    public string Set(EditSubject subject, string id, string field, string? text, string original, DateTime? when = null)
    {
        if (string.IsNullOrWhiteSpace(id)) return "There is nothing chosen to change.";
        if (!FieldsOf(subject).Contains(field)) return $"A {(subject == EditSubject.Scan ? "scan" : "bone")} has no \"{field}\" to change.";
        string wanted = Clean(field, text), before = Clean(field, field == Note ? "" : original);
        if (field is Name or Title && wanted.Length == 0)
            return $"A {(field == Name ? "name" : "title")} cannot be left empty. To go back to the original, put the original back.";
        int longest = LongestOf(field);
        if (wanted.Length > longest) return $"That is {wanted.Length:N0} characters; the most is {longest:N0}.";
        if (wanted.Any(c => char.IsControl(c) && c is not '\n' and not '\t')) return "The text holds characters that cannot be shown.";

        TextChange? now = EditOf(subject, id, field);
        if (wanted == before)
        {
            // The same as the original: nothing of the person's to keep.
            if (now != null) PutBack(subject, id, field);
            return "";
        }
        if (now != null && now.Text == wanted && now.Original == before) return "";

        _history.Record(What(subject, field, "change"), ToText(), run: $"{subject}:{id}:{field}");
        Dictionary<string, EditedThing> all = Of(subject);
        if (!all.TryGetValue(id, out EditedThing? thing)) all[id] = thing = new EditedThing();
        thing.Fields[field] = new TextChange
        {
            Text = wanted,
            Original = before,
            Changed = (when ?? DateTime.UtcNow).ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture),
        };
        return "";
    }

    /// <summary>Put one piece of text back as it was (a note is cleared). Returns false if it was not changed.</summary>
    public bool PutBack(EditSubject subject, string id, string field)
    {
        if (EditOf(subject, id, field) == null) return false;
        _history.Record(What(subject, field, "put back"), ToText());
        _history.EndRun();
        Dictionary<string, EditedThing> all = Of(subject);
        all[id].Fields.Remove(field);
        if (all[id].Fields.Count == 0) all.Remove(id);
        return true;
    }

    /// <summary>Put every piece of text on a scan or a bone back as it was. Returns how many were put back.</summary>
    public int PutBackAll(EditSubject subject, string id)
    {
        if (!Of(subject).TryGetValue(id, out EditedThing? thing) || thing.Fields.Count == 0) return 0;
        _history.Record($"put back everything on the {(subject == EditSubject.Scan ? "scan" : "bone")}", ToText());
        _history.EndRun();
        int count = thing.Fields.Count;
        Of(subject).Remove(id);
        return count;
    }

    private static string What(EditSubject subject, string field, string verb) => field switch
    {
        Title => $"{verb} the scan's title",
        Details => $"{verb} the scan's details",
        Name => $"{verb} the bone's name",
        _ => $"{verb} the note on the {(subject == EditSubject.Scan ? "scan" : "bone")}",
    };

    /// <summary>The next change starts a new step to take back, even if it is to the same text (typing stops, say).</summary>
    public void EndRun() => _history.EndRun();

    [JsonIgnore] public bool CanUndo => _history.CanUndo;
    [JsonIgnore] public bool CanRedo => _history.CanRedo;
    /// <summary>What the next undo would take back, in a few words.</summary>
    [JsonIgnore] public string UndoWhat => _history.UndoWhat;
    [JsonIgnore] public string RedoWhat => _history.RedoWhat;

    /// <summary>Take the last change back. Returns false if there was none.</summary>
    public bool Undo()
    {
        string? state = _history.Undo(ToText());
        if (state == null) return false;
        TakeFrom(FromText(state));
        return true;
    }

    /// <summary>Put back the change last taken back. Returns false if there was none.</summary>
    public bool Redo()
    {
        string? state = _history.Redo(ToText());
        if (state == null) return false;
        TakeFrom(FromText(state));
        return true;
    }

    private void TakeFrom(PersonalEdits other)
    {
        Scans = other.Scans;
        Bones = other.Bones;
    }

    /// <summary>
    /// A scan's id has changed (one of the person's own scans was renamed):
    /// what they wrote on it goes with it. Returns false, changing nothing,
    /// if something is already written on the new id. Not a step to take
    /// back on its own: the rename is taken back as a whole.
    /// </summary>
    public bool RenameScan(string oldId, string newId)
    {
        if (oldId == newId || !Scans.ContainsKey(oldId)) return true;
        if (Scans.ContainsKey(newId)) return false;
        Scans[newId] = Scans[oldId];
        Scans.Remove(oldId);
        return true;
    }

    // ---- Keeping on the computer ------------------------------------------------------

    /// <summary>Everything as text, as it is kept in the file.</summary>
    public string ToText() => JsonSerializer.Serialize(this, Options).Replace("\r\n", "\n") + "\n";

    /// <summary>What a person has written, from its text. Pieces that cannot be used are left out.</summary>
    public static PersonalEdits FromText(string text)
    {
        PersonalEdits edits = JsonSerializer.Deserialize<PersonalEdits>(text, Options) ?? new PersonalEdits();
        edits.Scans = Tidy(edits.Scans, EditSubject.Scan);
        edits.Bones = Tidy(edits.Bones, EditSubject.Bone);
        edits.Schema = 1;
        return edits;
    }

    private static Dictionary<string, EditedThing> Tidy(Dictionary<string, EditedThing>? all, EditSubject subject)
    {
        Dictionary<string, EditedThing> kept = new();
        foreach ((string id, EditedThing? thing) in all ?? new())
        {
            if (string.IsNullOrWhiteSpace(id) || thing?.Fields == null) continue;
            EditedThing clean = new();
            foreach ((string field, TextChange? edit) in thing.Fields)
            {
                if (edit == null || !FieldsOf(subject).Contains(field)) continue;
                edit.Text = Clean(field, edit.Text);
                edit.Original = Clean(field, edit.Original);
                edit.Changed ??= "";
                // A name or title left empty, or one the same as its original, is nothing of the person's.
                if (field is Name or Title && edit.Text.Length == 0) continue;
                if (field == Note && edit.Text.Length == 0) continue;
                if (field != Note && edit.Text == edit.Original) continue;
                clean.Fields[field] = edit;
            }
            if (clean.Fields.Count > 0) kept[id] = clean;
        }
        return kept;
    }

    /// <summary>Read from a file. A missing file is nothing written yet. A damaged one is nothing and a reason, with the damaged file copied aside first.</summary>
    public static PersonalEdits Load(string path, out string problem)
    {
        problem = "";
        if (path.Length == 0 || !File.Exists(path)) return new PersonalEdits();
        try
        {
            return FromText(File.ReadAllText(path));
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            problem = "Your own names, titles and notes could not be read: " + e.Message;
            try
            {
                File.Copy(path, path + ".damaged", overwrite: true);
                problem += $" The file was copied to {Path.GetFileName(path)}.damaged before starting afresh.";
            }
            catch (Exception copy) when (copy is IOException or UnauthorizedAccessException) { }
            return new PersonalEdits();
        }
    }

    /// <summary>Write to a file, beside it first and then in its place, so that a failure cannot leave half a file.</summary>
    public void Save(string path)
    {
        if (path.Length == 0) return;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temporary = path + ".writing";
        File.WriteAllText(temporary, ToText());
        File.Move(temporary, path, overwrite: true);
    }
}
