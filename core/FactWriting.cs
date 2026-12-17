// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Bones.Core;

/// <summary>
/// Writing the collection's facts in author mode (Stage 10, piece 10c-2;
/// board S7-write; page S7 as answered, D-275, answer 5: the team writes
/// them in the app, each with its source). Each change reads the pack's
/// facts file afresh, checks the fact as the pack's checks would, writes
/// the file (one fact to a line, the others left in their places) and then
/// gives the pack the file's facts, so that what is shown is what is
/// written. A file that could not be read is never written over.
/// </summary>
public static class FactWriting
{
    /// <summary>
    /// Add a fact to the collection, or change one in its place (keeping
    /// its id) when <paramref name="changingId"/> is given. Returns "" when
    /// written, else what is wrong (nothing is written then).
    /// </summary>
    public static string Keep(ContentPack pack, string path, Fact fact, string changingId = "", Func<Specimen, IReadOnlyList<Annotation>>? featuresOf = null)
    {
        if (path.Length == 0) return "The pack's facts file is not known: nothing was written.";
        FactsFile file = FactsFile.Load(path, own: false);
        if (file.Problem.Length > 0) return file.Problem + " Nothing was written: put the file right first.";
        Fact kept = fact.Copy();
        kept.Own = false;
        kept.Ask = false;
        if (changingId.Length > 0)
        {
            if (file.Find(changingId) == null) return "That fact is no longer in the pack's facts file: nothing was written.";
            kept.Id = changingId;
        }
        else kept.Id = file.NewId(kept);
        PackIssue? error = FactCheck.Problems(pack, kept, own: false, featuresOf).FirstOrDefault(i => i.Severity == IssueSeverity.Error);
        if (error != null) return error.Message;
        if (changingId.Length > 0) file.Change(changingId, kept);
        else file.Add(kept);
        return SaveAndShow(pack, file, path);
    }

    /// <summary>Take one of the collection's facts out of the pack's file. Returns "" when written, else what is wrong.</summary>
    public static string Remove(ContentPack pack, string path, string id)
    {
        if (path.Length == 0) return "The pack's facts file is not known: nothing was written.";
        FactsFile file = FactsFile.Load(path, own: false);
        if (file.Problem.Length > 0) return file.Problem + " Nothing was written: put the file right first.";
        if (!file.Remove(id)) return "That fact is no longer in the pack's facts file: nothing was written.";
        return SaveAndShow(pack, file, path);
    }

    /// <summary>
    /// The day an anatomist's check is kept with: the date typed, or today
    /// when a name is given with none; nothing without a name.
    /// </summary>
    public static string CheckedOn(string by, string on, DateTime today) =>
        by.Trim().Length == 0 ? on.Trim() : on.Trim().Length > 0 ? on.Trim() : today.ToString("yyyy-MM-dd");

    private static string SaveAndShow(ContentPack pack, FactsFile file, string path)
    {
        try
        {
            if (!file.Save(path)) return "The pack's facts file could not be written.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return "The pack's facts file could not be written: " + e.Message;
        }
        pack.Facts = file.Facts.ToList();
        return "";
    }
}
