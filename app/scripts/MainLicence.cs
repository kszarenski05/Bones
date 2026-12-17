// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using Bones.Core;
using Bones.Library;
using Godot;

namespace Bones;

/// <summary>
/// Help › Licence and usage… and the authors named in About Bones: the
/// original authors always first, the contributing authors beneath them
/// (CONTRIBUTORS.txt in the app's folder).
/// </summary>
public partial class Main
{
    private LicenceWindow? _licenceWindow;

    /// <summary>The list of contributing authors as it comes with the app, or "".</summary>
    private static string ContributorsText()
    {
        string file = "res://" + Authorship.ContributorsFileName;
        return FileAccess.FileExists(file) ? FileAccess.GetFileAsString(file) : "";
    }

    /// <summary>The parts made by others that come with the app, a line each with its licence: the scans of the collection by their licences, the whole skeleton, the type, the scheduler, the engine and .NET.</summary>
    private List<string> ThirdPartyLines()
    {
        List<string> lines = new();
        if (_pack != null)
        {
            List<Specimen> collection = _pack.Specimens.Where(s => !_pack.IsOwn(s) && !s.Generic).ToList();
            int generic = _pack.Specimens.Count(s => !_pack.IsOwn(s) && s.Generic);
            foreach (IGrouping<string, Specimen> licence in collection.GroupBy(s => s.Provenance.Licence.Length > 0 ? s.Provenance.Licence : "its own licence").OrderBy(g => g.Key, System.StringComparer.Ordinal))
                lines.Add($"The scans of real bone in the collection ({licence.Count()}): {licence.Key}, each with its credit line under Help › Sources and licences….");
            if (_pack.Skeleton is { } skeleton)
                lines.Add($"The whole skeleton{(generic > 0 ? $" and the generic model of each bone and tooth ({generic})" : "")}, made from BodyParts3D: {(skeleton.Licence.Length > 0 ? skeleton.Licence : "its own licence")}. {skeleton.Credit}".Trim());
        }
        lines.Add($"The type, {Bones.Ui.Look.TypeCredit}.");
        lines.Add("The review scheduler, a port of py-fsrs by Open Spaced Repetition: the MIT licence.");
        lines.Add("The names of bones and landmarks, from Terminologia Anatomica (FIPAT): the terms alone, which FIPAT puts in the public domain.");
        lines.Add("The Godot Engine and .NET, which the app is made with and runs on: their own licences and notices, under Help › Sources and licences….");
        return lines;
    }

    private void OpenLicence()
    {
        if (_licenceWindow == null)
        {
            _licenceWindow = new LicenceWindow { Name = "Licence" };
            AddChild(_licenceWindow);
        }
        _licenceWindow.Open(Authorship.ContributingAuthors(ContributorsText()), ThirdPartyLines());
    }
}
