// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.IO;
using Bones.Core;
using Godot;

namespace Bones;

/// <summary>
/// Facts about the bones (Stage 10, page S7 as answered, D-275): the
/// collection's come with the pack (facts.json, written by the team in
/// author mode); a person's own are kept here, on their computer with their
/// marks, never in the collection, and go into a copy of a model they save
/// (D-198). The Facts part of the right edge, the windows that write a fact
/// and the questions asked from them come in later pieces; until then
/// nothing on screen shows them.
/// </summary>
public partial class Main
{
    private FactsFile _ownFacts = new() { Own = true };
    private string? _ownFactsFileOverride;

    /// <summary>The person's own facts are kept on this computer. Test runs keep none unless they name a file.</summary>
    private string OwnFactsFile() => _ownFactsFileOverride ?? (LayoutIsKept ? Path.Combine(OS.GetUserDataDir(), FactsFile.OwnFileName) : "");

    private void LoadOwnFacts()
    {
        _ownFacts = FactsFile.Load(OwnFactsFile(), own: true);
        if (_ownFacts.Problem.Length > 0) GD.PrintErr(_ownFacts.Problem);
    }

    private bool SaveOwnFacts()
    {
        // What the Study panel and the planner say of the questions beyond names follows one's own facts (the ready-made Beyond names greyed or ready).
        StudyScansChanged();
        try
        {
            return _ownFacts.Save(OwnFactsFile());
        }
        catch (System.Exception e) when (e is IOException or System.UnauthorizedAccessException)
        {
            GD.PrintErr("Your own facts could not be saved: " + e.Message);
            return false;
        }
    }

    /// <summary>The person's own facts that hold for a bone (either side), about it and its landmarks.</summary>
    private List<Fact> OwnFactsOf(Bone bone) => _pack == null ? new List<Fact>() : FactLookup.Of(_pack, _ownFacts.Facts, ContentPack.StemOf(bone));
}
