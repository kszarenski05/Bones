// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;

namespace Bones.Core.Import.Sources;

/// <summary>One file a source's download service offers: its format and a temporary address.</summary>
public sealed class DownloadOffer
{
    /// <summary>"glb" (one file) or "gltf" (a zip holding scene.gltf, scene.bin and any colour images).</summary>
    public string Format { get; init; } = "";
    public string Url { get; init; } = "";
    /// <summary>Size in bytes as the service states it, or 0.</summary>
    public long Size { get; init; }
}

/// <summary>What a source website's own record says about one model.</summary>
public sealed class SourceRecord
{
    public string Site { get; init; } = "";
    public string Uid { get; init; } = "";
    public string Title { get; init; } = "";
    public string PageUrl { get; init; } = "";
    /// <summary>The model's name as it appears in the page address and in the downloaded file's name.</summary>
    public string Slug { get; init; } = "";
    public string Author { get; init; } = "";
    public string AuthorUsername { get; init; } = "";
    public string Description { get; init; } = "";
    /// <summary>Short licence name such as "CC BY 4.0", or the site's wording when it is not a Creative Commons licence.</summary>
    public string Licence { get; init; } = "";
    public string LicenceFullName { get; init; } = "";
    public string LicenceUrl { get; init; } = "";
    public string LicenceRequirements { get; init; } = "";
    public int Triangles { get; init; }
    public int Points { get; init; }
    public List<string> Tags { get; init; } = new();
    public string Published { get; init; } = "";
    public bool Downloadable { get; init; }
    /// <summary>The sentence in which the page says the bone is real, shortened, or empty.</summary>
    public string RealWording { get; init; } = "";
    /// <summary>Address of a small picture of the model from its page, or empty.</summary>
    public string ThumbnailUrl { get; init; } = "";
    /// <summary>
    /// What the page's record held on the day it was read, as sentences for
    /// the scan's own record, so that the facts stay with the scan if the
    /// page changes or goes away.
    /// </summary>
    public string Details(string readOn)
    {
        System.Text.StringBuilder text = new($"From {Site}'s record for the page, read on {readOn}:");
        System.Collections.Generic.List<string> facts = new();
        if (Published.Length > 0) facts.Add($"published {Published}");
        if (Triangles > 0) facts.Add(Points > 0
            ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Triangles:N0} triangles and {Points:N0} points")
            : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Triangles:N0} triangles"));
        if (LicenceFullName.Length > 0 || Licence.Length > 0)
            facts.Add("licence " + (LicenceFullName.Length > 0 ? LicenceFullName : Licence) + (LicenceUrl.Length > 0 ? $" ({LicenceUrl})" : ""));
        if (AuthorUsername.Length > 0) facts.Add($"author's account \"{AuthorUsername}\"");
        if (Tags.Count > 0) facts.Add("tags " + string.Join(", ", Tags));
        text.Append(' ').Append(facts.Count > 0 ? string.Join("; ", facts) : "no details").Append('.');
        if (RealWording.Length > 0) text.Append($" The page says: \"{RealWording}\"");
        else if (NotRealWording.Length == 0) text.Append(" The page does not say whether the bone is real.");
        return text.ToString();
    }

    /// <summary>The credit line in the form the site gives for copying.</summary>
    public string CreditLine { get; init; } = "";
    /// <summary>True when the description says in so many words that the specimen is real.</summary>
    public bool SaysReal { get; init; }
    /// <summary>The sentence of the description that suggests this is not a real bone, or empty.</summary>
    public string NotRealWording { get; init; } = "";
    /// <summary>How the bone was scanned, when the page's tags or description make it plain; otherwise empty.</summary>
    public string SuggestedMethod { get; init; } = "";
    /// <summary>The tags or words the suggestion rests on.</summary>
    public string SuggestedMethodBasis { get; init; } = "";
}
