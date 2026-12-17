// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Bones.Core.Import;

/// <summary>Everything the import wizard collects about one scan.</summary>
public sealed class ImportRequest
{
    public string ScanFile { get; set; } = "";
    public string TextureFile { get; set; } = "";

    public string BoneId { get; set; } = "";
    public SpecimenKind Kind { get; set; } = SpecimenKind.Reference;
    public string Age { get; set; } = "";
    public string Condition { get; set; } = "";
    public string Individual { get; set; } = "";

    public string Source { get; set; } = "";
    public string PageUrl { get; set; } = "";
    public string Licence { get; set; } = "";
    public bool HasWrittenPermission { get; set; }
    /// <summary>The person importing has confirmed the licence allows selling and changing the scan.</summary>
    public bool LicenceConfirmed { get; set; }
    /// <summary>The person importing has confirmed this is a scan of a real bone, not a cast, model or drawing.</summary>
    public bool RealBoneConfirmed { get; set; }
    /// <summary>A generic model of the bone from a reference database (BodyParts3D, D-300), not a scan of a real bone: it needs no confirmation that it is real bone, and its record says it is generic.</summary>
    public bool Generic { get; set; }
    /// <summary>The words the scan's id is made from, when not its source (for example "bp3d").</summary>
    public string IdSource { get; set; } = "";
    public string Attribution { get; set; } = "";
    public string Method { get; set; } = "";
    /// <summary>The units the file is in: mm, cm, m or in.</summary>
    public string Units { get; set; } = "";
    /// <summary>
    /// When the file states its own units and they give it a believable
    /// size, use those in place of <see cref="Units"/>. For scans read
    /// from a folder, where the units were given for the folder as a whole.
    /// </summary>
    public bool PreferUnitsInFile { get; set; }
    /// <summary>The person importing has checked that these units give the scan its real size.</summary>
    public bool UnitsChecked { get; set; }
    public string ReviewNote { get; set; } = "";
    public string Downloaded { get; set; } = "";
    /// <summary>What a check against the source's own record found, in a sentence, or empty if none was made.</summary>
    public string SourceCheck { get; set; } = "";
    /// <summary>What kind of copy the scan file is, when it is not the author's own file, in a sentence; otherwise empty.</summary>
    public string FileNote { get; set; } = "";
    /// <summary>How the scan came in, as the first sentence of its record's notes; empty for the import wizard.</summary>
    public string Origin { get; set; } = "";
}

public static class ImportRules
{
    public const string NotStated = "not stated by the source";

    /// <summary>Number to multiply the file's coordinates by to get millimetres, or 0 if the units are not recognised.</summary>
    public static double MillimetresPer(string units) => units.Trim().ToLowerInvariant() switch
    {
        "mm" or "millimetres" or "millimeters" => 1.0,
        "cm" or "centimetres" or "centimeters" => 10.0,
        "m" or "metres" or "meters" => 1000.0,
        "in" or "inches" or "inch" => 25.4,
        _ => 0.0,
    };

    /// <summary>
    /// Whether a licence lets the scan ship in a product that is sold and
    /// lets the scan be processed. Returns a reason when it does not.
    /// </summary>
    public static (bool Allowed, string Message) CheckLicence(string licence, bool hasWrittenPermission)
    {
        if (string.IsNullOrWhiteSpace(licence)) return (false, "Choose or enter the licence shown on the source page.");

        string[] words = licence.ToUpperInvariant().Split(
            new[] { ' ', '-', '_', '.', ',', '/', '(', ')' }, StringSplitOptions.RemoveEmptyEntries);
        string joined = string.Concat(words);
        bool nonCommercial = words.Contains("NC") || joined.Contains("NONCOMMERCIAL");
        bool noDerivatives = words.Contains("ND") || joined.Contains("NODERIV");
        bool shareAlike = words.Contains("SA") || joined.Contains("SHAREALIKE");
        if (words.Contains("EDITORIAL") && !hasWrittenPermission)
            return (false, "An editorial licence does not allow commercial use. It cannot be used unless the owner gives written permission.");

        if ((nonCommercial || noDerivatives) && !hasWrittenPermission)
        {
            string why = nonCommercial && noDerivatives ? "non-commercial use only and no changes"
                : nonCommercial ? "non-commercial use only" : "no changes to the work";
            return (false, $"This licence allows {why}. It cannot be used unless the owner gives written permission.");
        }
        if (shareAlike) return (true, "Share-alike: meshes made from this scan must be published under the same licence.");
        return (true, "");
    }

    /// <summary>Everything that stops an import, in plain words. Empty means it can go ahead.</summary>
    public static List<string> Problems(ImportRequest request, ContentPack pack, bool own = false)
    {
        List<string> problems = new();
        void Need(bool ok, string message) { if (!ok) problems.Add(message); }

        Need(request.ScanFile.Length > 0 && System.IO.File.Exists(request.ScanFile), "Choose the scan file.");
        Need(request.TextureFile.Length == 0 || System.IO.File.Exists(request.TextureFile), "The colour image could not be found.");
        if (own)
        {
            // A person's own scan, for their own use: it needs a file and its units, and a bone if one is named.
            Need(request.BoneId.Length == 0 || pack.BoneById(request.BoneId) != null, "That bone is not one the app knows.");
            Need(MillimetresPer(request.Units) > 0, "Choose the units the file is in.");
            return problems;
        }
        Need(pack.BoneById(request.BoneId) != null, "Choose which bone this is.");
        Need(request.RealBoneConfirmed || request.Generic, "Confirm that this is a scan of a real bone, not a cast, a model or a drawing.");

        if (request.Kind == SpecimenKind.Juvenile)
            Need(IsStated(request.Age), "A juvenile specimen needs the age or age range the source states.");
        if (request.Kind == SpecimenKind.Pathological)
            Need(IsStated(request.Condition), "A pathological specimen needs the condition the source states.");

        Need(!string.IsNullOrWhiteSpace(request.Source), "Say where the scan came from.");
        (bool allowed, string licenceMessage) = CheckLicence(request.Licence, request.HasWrittenPermission);
        if (!allowed) problems.Add(licenceMessage);
        Need(!allowed || request.LicenceConfirmed, "Confirm that the licence allows the scan to be sold as part of an app and to be changed.");
        Need(!string.IsNullOrWhiteSpace(request.Attribution), "Paste the credit line from the source page.");
        Need(!string.IsNullOrWhiteSpace(request.Method), "Say how the bone was scanned.");
        Need(MillimetresPer(request.Units) > 0, "Choose the units the file is in.");
        return problems;
    }

    private static bool IsStated(string value) =>
        !string.IsNullOrWhiteSpace(value) && !value.Trim().Equals(NotStated, StringComparison.OrdinalIgnoreCase)
        && !value.Trim().Equals("unknown", StringComparison.OrdinalIgnoreCase);

    /// <summary>A new id such as "femur_l_example_university", made unique among the existing ones.</summary>
    public static string MakeSpecimenId(string boneId, string source, IEnumerable<string> existingIds)
    {
        StringBuilder slug = new();
        foreach (char c in source.ToLowerInvariant())
        {
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9') slug.Append(c);
            else if (slug.Length > 0 && slug[^1] != '_') slug.Append('_');
            if (slug.Length >= 24) break;
        }
        string stem = boneId + "_" + slug.ToString().Trim('_');
        stem = stem.TrimEnd('_');

        HashSet<string> taken = new(existingIds);
        if (!taken.Contains(stem)) return stem;
        for (int n = 2; ; n++)
        {
            string candidate = $"{stem}_{n}";
            if (!taken.Contains(candidate)) return candidate;
        }
    }

    /// <summary>The record that goes into specimens.json for an import.</summary>
    public static Specimen ToSpecimen(ImportRequest request, string id, string displayMeshPath, string resolution, IEnumerable<string> processingNotes)
    {
        string licence = request.Licence.Trim() + (request.HasWrittenPermission ? " (written permission held)" : "");
        return new Specimen
        {
            Id = id,
            Bone = request.BoneId.Length > 0 ? request.BoneId : ContentPack.UnknownBoneId,
            Kind = request.Kind,
            Age = string.IsNullOrWhiteSpace(request.Age) ? NotStated : request.Age.Trim(),
            Condition = string.IsNullOrWhiteSpace(request.Condition) ? NotStated : request.Condition.Trim(),
            Individual = string.IsNullOrWhiteSpace(request.Individual) ? "unknown" : request.Individual.Trim(),
            Meshes = new SpecimenMeshes { Display = displayMeshPath },
            Provenance = new Provenance
            {
                Source = request.Source.Trim(),
                PageUrl = request.PageUrl.Trim(),
                Licence = licence,
                Attribution = request.Attribution.Trim(),
                Method = request.Method.Trim(),
                Resolution = resolution,
                Units = "millimetres" + (MillimetresPer(request.Units) == 1.0 ? "" : $" (converted from {request.Units.Trim()})"),
                Downloaded = request.Downloaded.Trim(),
                Notes = string.Join(" ", processingNotes),
            },
            Review = request.ReviewNote.Trim(),
            Generic = request.Generic,
        };
    }
}
