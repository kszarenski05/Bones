// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Bones.Core.Import.Sources;

/// <summary>
/// Reads Sketchfab's public record for a model: title, author, licence,
/// description and triangle count. No account is needed for this. The files
/// themselves are not fetched here: Sketchfab gives the original scan file
/// only to a signed-in person through its own download page.
/// </summary>
public static class SketchfabSource
{
    private static readonly Regex UidAtEnd = new("(?:^|[-/])(?<uid>[0-9a-f]{32})(?:$|[/?#])", RegexOptions.IgnoreCase);
    private static readonly Regex SlugAndUid = new("/3d-models/(?<slug>[^/?#]*)-(?<uid>[0-9a-f]{32})", RegexOptions.IgnoreCase);

    public static bool IsSketchfabAddress(string address)
    {
        if (!Uri.TryCreate(address.Trim(), UriKind.Absolute, out Uri? uri)) return false;
        string host = uri.Host.ToLowerInvariant();
        return host == "skfb.ly" || host == "sketchfab.com" || host.EndsWith(".sketchfab.com");
    }

    /// <summary>Picks the model's id out of a page address such as https://sketchfab.com/3d-models/human-femur-a9c1...</summary>
    public static bool TryGetUid(string address, out string uid)
    {
        uid = "";
        if (!Uri.TryCreate(address.Trim(), UriKind.Absolute, out Uri? uri)) return false;
        string host = uri.Host.ToLowerInvariant();
        if (host != "sketchfab.com" && !host.EndsWith(".sketchfab.com")) return false;
        Match match = UidAtEnd.Match(uri.AbsolutePath);
        if (!match.Success) return false;
        uid = match.Groups["uid"].Value.ToLowerInvariant();
        return true;
    }

    /// <summary>
    /// Fetch and read the record for a page address. Short skfb.ly links are
    /// followed to the full address first.
    /// </summary>
    public static async Task<SourceRecord> LookUpAsync(string address, HttpMessageHandler? handler = null, CancellationToken cancel = default)
    {
        address = address.Trim();
        if (!IsSketchfabAddress(address))
            throw new InvalidOperationException("That is not a Sketchfab page address. It should start with https://sketchfab.com/3d-models/ or https://skfb.ly/.");

        using HttpClient client = new(handler ?? new SocketsHttpHandler { AllowAutoRedirect = false }, disposeHandler: handler == null)
        {
            Timeout = TimeSpan.FromSeconds(25),
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("BonesScanImporter/1.0");

        try
        {
            // A short link answers with the full address; follow it, but only within Sketchfab.
            for (int hop = 0; hop < 4 && !TryGetUid(address, out _); hop++)
            {
                using HttpResponseMessage redirect = await client.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false);
                Uri? next = redirect.Headers.Location;
                if ((int)redirect.StatusCode is < 300 or >= 400 || next == null) break;
                if (!next.IsAbsoluteUri) next = new Uri(new Uri(address), next);
                if (!IsSketchfabAddress(next.ToString())) break;
                address = next.ToString();
            }
            if (!TryGetUid(address, out string uid))
                throw new InvalidOperationException("That address does not lead to a Sketchfab model page.");

            using HttpResponseMessage response = await client.GetAsync($"https://api.sketchfab.com/v3/models/{uid}", cancel).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
                throw new InvalidOperationException("Sketchfab has no public model at that address. It may be private or removed.");
            if (response.StatusCode == (HttpStatusCode)429)
                throw new InvalidOperationException("Sketchfab is asking for a pause between requests. Try again in a minute.");
            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException($"Sketchfab answered with an error ({(int)response.StatusCode}). Try again later.");
            return Parse(await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false));
        }
        catch (HttpRequestException)
        {
            throw new InvalidOperationException("Sketchfab could not be reached. Check the internet connection.");
        }
        catch (TaskCanceledException) when (!cancel.IsCancellationRequested)
        {
            throw new InvalidOperationException("Sketchfab took too long to answer. Try again.");
        }
    }

    // ---- Sketchfab's download service ---------------------------------------------

    /// <summary>The formats the download service is asked for, best first. It never offers the author's original file.</summary>
    private static readonly string[] WantedFormats = { "glb", "gltf" };

    /// <summary>The file a download of this kind is kept as, named after the model.</summary>
    public static string ConvertedFileName(string slug, string format) =>
        (slug.Length > 0 ? slug : "model") + (format == "glb" ? "-sketchfab.glb" : "-sketchfab-gltf.zip");

    /// <summary>True if the text could be an API token: one unbroken run of letters and digits.</summary>
    public static bool LooksLikeToken(string token) =>
        token.Length is >= 16 and <= 128 && token.All(c => c < 128 && (char.IsLetterOrDigit(c) || c is '-' or '_'));

    /// <summary>Read the download service's answer: a temporary address for each format it offers.</summary>
    public static List<DownloadOffer> ParseDownloadOffers(string json)
    {
        List<DownloadOffer> offers = new();
        using JsonDocument document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object) return offers;
        foreach (string format in WantedFormats)
        {
            if (!document.RootElement.TryGetProperty(format, out JsonElement entry) || entry.ValueKind != JsonValueKind.Object) continue;
            string url = entry.TryGetProperty("url", out JsonElement u) && u.ValueKind == JsonValueKind.String ? u.GetString() ?? "" : "";
            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? address) || address.Scheme != Uri.UriSchemeHttps) continue;
            long size = entry.TryGetProperty("size", out JsonElement s) && s.ValueKind == JsonValueKind.Number && s.TryGetInt64(out long bytes) ? bytes : 0;
            offers.Add(new DownloadOffer { Format = format, Url = url, Size = size });
        }
        return offers;
    }

    /// <summary>
    /// Ask Sketchfab's download service for a model, signed in with the
    /// person's own API token. The service hands out Sketchfab's converted
    /// copy (GLB, or glTF in a zip), never the author's original file. The
    /// token goes to api.sketchfab.com only, in this one request.
    /// </summary>
    public static async Task<DownloadOffer> RequestDownloadAsync(string uid, string token, HttpMessageHandler? handler = null, CancellationToken cancel = default)
    {
        token = token.Trim();
        if (!Regex.IsMatch(uid, "^[0-9a-f]{32}$")) throw new InvalidOperationException("That is not a Sketchfab model.");
        if (!LooksLikeToken(token))
            throw new InvalidOperationException("That does not look like a Sketchfab API token. It is the long run of letters and digits on your Sketchfab account's Password & API settings page.");

        using HttpClient client = new(handler ?? new SocketsHttpHandler { AllowAutoRedirect = false }, disposeHandler: handler == null) { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("BonesScanImporter/1.0");
        using HttpRequestMessage request = new(HttpMethod.Get, $"https://api.sketchfab.com/v3/models/{uid}/download");
        request.Headers.TryAddWithoutValidation("Authorization", "Token " + token);
        try
        {
            using HttpResponseMessage response = await client.SendAsync(request, cancel).ConfigureAwait(false);
            switch ((int)response.StatusCode)
            {
                case 401:
                    throw new InvalidOperationException("Sketchfab did not accept the API token. Check it against your Sketchfab account's Password & API settings page.");
                case 403:
                    throw new InvalidOperationException("Sketchfab does not let this account download this model through its download service. Download it from the page in the browser instead.");
                case 404:
                    throw new InvalidOperationException("Sketchfab's download service has no download for this model. Download it from the page in the browser instead.");
                case 429:
                    throw new InvalidOperationException("Sketchfab is asking for a pause between downloads. Try again later.");
            }
            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException($"Sketchfab's download service answered with an error ({(int)response.StatusCode}). Try again later.");
            List<DownloadOffer> offers;
            try
            {
                offers = ParseDownloadOffers(await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false));
            }
            catch (JsonException)
            {
                throw new InvalidOperationException("Sketchfab's download service gave an answer that could not be read.");
            }
            if (offers.Count == 0)
                throw new InvalidOperationException("Sketchfab's download service offers this model in no format that can be read here (GLB or glTF).");
            return offers[0];
        }
        catch (HttpRequestException)
        {
            throw new InvalidOperationException("Sketchfab could not be reached. Check the internet connection.");
        }
        catch (TaskCanceledException) when (!cancel.IsCancellationRequested)
        {
            throw new InvalidOperationException("Sketchfab took too long to answer. Try again.");
        }
    }

    /// <summary>The largest converted copy that will be fetched.</summary>
    public const long LargestDownload = 4L * 1024 * 1024 * 1024;

    /// <summary>
    /// Fetch the file an offer points to into a folder, under the model's
    /// name. The address is temporary and already signed, so nothing about
    /// the person is sent with this request. A file of the same name and
    /// size that is already there is used as it is. Returns the file's path.
    /// </summary>
    public static async Task<string> DownloadAsync(DownloadOffer offer, string folder, string slug, Action<string>? progress = null,
        HttpMessageHandler? handler = null, CancellationToken cancel = default)
    {
        if (!Uri.TryCreate(offer.Url, UriKind.Absolute, out Uri? address) || address.Scheme != Uri.UriSchemeHttps)
            throw new InvalidOperationException("Sketchfab's download service gave an address that cannot be used.");
        if (offer.Size > LargestDownload) throw new InvalidOperationException("That file is larger than a scan download should be. It was not fetched.");
        Directory.CreateDirectory(folder);
        string target = Path.Combine(folder, ConvertedFileName(slug, offer.Format));
        if (File.Exists(target) && offer.Size > 0 && new FileInfo(target).Length == offer.Size) return target;

        using HttpClient client = new(handler ?? new SocketsHttpHandler { AllowAutoRedirect = true, MaxAutomaticRedirections = 3 }, disposeHandler: handler == null) { Timeout = TimeSpan.FromMinutes(60) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("BonesScanImporter/1.0");
        string temporary = target + ".downloading";
        try
        {
            using HttpResponseMessage response = await client.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException($"The file could not be fetched ({(int)response.StatusCode}). The address Sketchfab gives lasts only a few minutes; try again.");
            long expected = response.Content.Headers.ContentLength ?? offer.Size;
            if (expected > LargestDownload) throw new InvalidOperationException("That file is larger than a scan download should be. It was not fetched.");
            await using (Stream from = await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false))
            await using (FileStream to = new(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
            {
                byte[] block = new byte[1 << 16];
                long done = 0, lastSaid = -1;
                for (int read; (read = await from.ReadAsync(block, cancel).ConfigureAwait(false)) > 0;)
                {
                    done += read;
                    if (done > LargestDownload) throw new InvalidOperationException("That file is larger than a scan download should be. It was not fetched.");
                    await to.WriteAsync(block.AsMemory(0, read), cancel).ConfigureAwait(false);
                    long megabytes = done / 1048576;
                    if (megabytes != lastSaid)
                    {
                        lastSaid = megabytes;
                        progress?.Invoke(expected > 0 ? $"Downloading: {megabytes} of {Math.Max(1, expected / 1048576)} MB" : $"Downloading: {megabytes} MB");
                    }
                }
                if (done == 0) throw new InvalidOperationException("Sketchfab sent an empty file. Try again.");
                if (expected > 0 && done != expected) throw new InvalidOperationException("The download stopped part way. Try again.");
            }
            File.Move(temporary, target, overwrite: true);
            return target;
        }
        catch (HttpRequestException)
        {
            throw new InvalidOperationException("The download was interrupted. Check the internet connection and try again.");
        }
        catch (TaskCanceledException) when (!cancel.IsCancellationRequested)
        {
            throw new InvalidOperationException("The download took too long. Try again.");
        }
        finally
        {
            try
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
            catch (IOException)
            {
                // A leftover part-file does no harm; the next download writes over it.
            }
        }
    }

    /// <summary>Read a model record as Sketchfab's data service returns it.</summary>
    public static SourceRecord Parse(string json)
    {
        JsonElement root;
        try
        {
            root = JsonDocument.Parse(json).RootElement;
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("Sketchfab's answer could not be read.");
        }
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidOperationException("Sketchfab's answer could not be read.");

        string Text(JsonElement from, string key) =>
            from.ValueKind == JsonValueKind.Object && from.TryGetProperty(key, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        int Number(JsonElement from, string key) =>
            from.TryGetProperty(key, out JsonElement v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) ? n : 0;
        JsonElement Part(string key) => root.TryGetProperty(key, out JsonElement v) ? v : default;

        JsonElement user = Part("user"), licence = Part("license");
        string title = Text(root, "name").Trim();
        string pageUrl = Text(root, "viewerUrl").Trim();
        string uid = Text(root, "uid").Trim();
        if (uid.Length == 0 || title.Length == 0) throw new InvalidOperationException("Sketchfab's answer does not describe a model.");
        if (pageUrl.Length == 0) pageUrl = "https://sketchfab.com/models/" + uid;

        string author = Text(user, "displayName").Trim();
        if (author.Length == 0) author = Text(user, "username").Trim();
        string description = Regex.Replace(Text(root, "description"), "\\s+", " ").Trim();
        List<string> tags = new();
        if (Part("tags").ValueKind == JsonValueKind.Array)
            foreach (JsonElement tag in Part("tags").EnumerateArray())
                if (Text(tag, "name").Length > 0) tags.Add(Text(tag, "name"));

        string fullName = Text(licence, "fullName").Trim();
        if (fullName.Length == 0) fullName = Text(licence, "label").Trim();
        string licenceUrl = Text(licence, "url").Trim();
        string credit = fullName.Length == 0 ? ""
            : $"\"{title}\" ({pageUrl}) by {author} is licensed under {fullName}{(licenceUrl.Length > 0 ? $" ({licenceUrl})" : "")}.";

        Match slug = SlugAndUid.Match(pageUrl);
        (string method, string basis) = SuggestMethod(tags, description);
        (bool saysReal, string notReal) = ReadRealBoneWording(description);

        return new SourceRecord
        {
            Site = "Sketchfab",
            Uid = uid,
            Title = title,
            PageUrl = pageUrl,
            Slug = slug.Success ? slug.Groups["slug"].Value : "",
            Author = author,
            AuthorUsername = Text(user, "username").Trim(),
            Description = description,
            Licence = ShortLicence(Text(licence, "slug"), fullName, licenceUrl),
            LicenceFullName = fullName,
            LicenceUrl = licenceUrl,
            LicenceRequirements = Text(licence, "requirements").Trim(),
            Triangles = Number(root, "faceCount"),
            Points = Number(root, "vertexCount"),
            Tags = tags,
            Published = Text(root, "publishedAt").Length >= 10 ? Text(root, "publishedAt")[..10] : "",
            Downloadable = root.TryGetProperty("isDownloadable", out JsonElement d) && d.ValueKind == JsonValueKind.True,
            ThumbnailUrl = Thumbnail(Part("thumbnails")),
            CreditLine = credit,
            SaysReal = saysReal,
            RealWording = saysReal ? RealSentence(description) : "",
            NotRealWording = notReal,
            SuggestedMethod = method,
            SuggestedMethodBasis = basis,
        };
    }

    /// <summary>The page's own picture of the model nearest 400 pixels wide, if it is on Sketchfab's servers.</summary>
    private static string Thumbnail(JsonElement thumbnails)
    {
        if (thumbnails.ValueKind != JsonValueKind.Object || !thumbnails.TryGetProperty("images", out JsonElement images) || images.ValueKind != JsonValueKind.Array) return "";
        string best = "";
        int bestGap = int.MaxValue;
        foreach (JsonElement image in images.EnumerateArray())
        {
            if (image.ValueKind != JsonValueKind.Object || !image.TryGetProperty("url", out JsonElement url) || url.ValueKind != JsonValueKind.String) continue;
            int width = image.TryGetProperty("width", out JsonElement w) && w.ValueKind == JsonValueKind.Number && w.TryGetInt32(out int n) ? n : 0;
            string address = url.GetString() ?? "";
            if (!IsSketchfabAddress(address)) continue;
            if (Math.Abs(width - 400) < bestGap) { bestGap = Math.Abs(width - 400); best = address; }
        }
        return best;
    }

    /// <summary>Fetch a small file (the page's picture of the model) from Sketchfab's servers.</summary>
    public static async Task<byte[]> FetchPictureAsync(string address, HttpMessageHandler? handler = null, CancellationToken cancel = default)
    {
        if (!IsSketchfabAddress(address)) throw new InvalidOperationException("The picture is not on Sketchfab's servers.");
        using HttpClient client = new(handler ?? new SocketsHttpHandler { AllowAutoRedirect = false }, disposeHandler: handler == null)
        {
            Timeout = TimeSpan.FromSeconds(25),
            MaxResponseContentBufferSize = 8 * 1024 * 1024,
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("BonesScanImporter/1.0");
        try
        {
            using HttpResponseMessage response = await client.GetAsync(address, cancel).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) throw new InvalidOperationException("The picture could not be fetched.");
            return await response.Content.ReadAsByteArrayAsync(cancel).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            throw new InvalidOperationException("The picture could not be fetched.");
        }
    }

    /// <summary>
    /// The licence in the short form the rest of the importer uses. Creative
    /// Commons licences become "CC BY 4.0" and the like; anything else keeps
    /// the site's own wording, so that it is read by a person and not assumed.
    /// </summary>
    private static string ShortLicence(string slug, string fullName, string url)
    {
        slug = slug.Trim().ToLowerInvariant();
        string version = Regex.Match(url, "/([0-9]+\\.[0-9]+)/?$").Groups[1].Value;
        if (slug == "cc0") return "CC0";
        if (slug is "by" or "by-sa" or "by-nd" or "by-nc" or "by-nc-sa" or "by-nc-nd")
            return $"CC {slug.ToUpperInvariant()}{(version.Length > 0 ? " " + version : "")}";
        return fullName.Length > 0 ? "Sketchfab " + fullName : "";
    }

    private static readonly (string Method, string[] Words)[] MethodWords =
    {
        ("micro-CT", new[] { "micro-ct", "microct", "micro ct", "µct" }),
        ("CT", new[] { "ct", "ct-scan", "ctscan", "computed-tomography", "computed tomography" }),
        ("Photogrammetry", new[] { "photogrammetry", "photoscan", "agisoft", "metashape", "realitycapture", "reality capture" }),
        ("Structured-light scan", new[] { "einscan", "einscan-s", "afinia", "es360", "artec", "structured-light", "structured light" }),
        ("Laser scan", new[] { "nextengine", "laser-scan", "laser scan", "laserscan" }),
    };

    /// <summary>
    /// How the bone was scanned, if the page's tags or description name a
    /// scanner or technique. Returns nothing when two different techniques
    /// are named, so that a person decides.
    /// </summary>
    private static (string Method, string Basis) SuggestMethod(List<string> tags, string description)
    {
        List<(string Method, string Word)> found = new();
        string text = " " + description.ToLowerInvariant() + " ";
        foreach ((string method, string[] words) in MethodWords)
        {
            foreach (string word in words)
            {
                bool inTags = tags.Any(t => t.Equals(word, StringComparison.OrdinalIgnoreCase));
                bool inText = Regex.IsMatch(text, "(?<![a-z0-9-])" + Regex.Escape(word) + "(?![a-z0-9-])");
                if (inTags || inText) found.Add((method, word));
            }
        }
        // "micro-ct" also contains "ct": the more exact one wins.
        if (found.Any(f => f.Method == "micro-CT")) found.RemoveAll(f => f.Method == "CT");
        List<string> methods = found.Select(f => f.Method).Distinct().ToList();
        if (methods.Count != 1) return ("", "");
        return (methods[0], string.Join(", ", found.Select(f => f.Word).Distinct()));
    }

    private static readonly Regex NotReal = new(
        "not\\s+(a\\s+)?real|plastic|model\\s+bone|bone\\s+model|replica|\\bcasts?\\b|\\bcasting\\b|3d[\\s-]?print|sculpt|synthetic|artificial|sawbones?",
        RegexOptions.IgnoreCase);
    private static readonly Regex Real = new("\\breal\\s+(human\\s+)?[a-z]", RegexOptions.IgnoreCase);

    /// <summary>
    /// Whether the description says the specimen is real, and any sentence
    /// suggesting it is not (a plastic model, a cast, a replica). The second
    /// is only ever shown to a person to read; it decides nothing by itself.
    /// </summary>
    /// <summary>The first sentence that says the specimen is real, kept short enough to show beside a tick box.</summary>
    public static string RealSentence(string description)
    {
        foreach (string sentence in Regex.Split(description, "(?<=[.!?])\\s+"))
        {
            if (!Real.IsMatch(sentence) || Regex.IsMatch(sentence, "not\\s+(a\\s+)?real", RegexOptions.IgnoreCase)) continue;
            string plain = Regex.Replace(sentence, "\\s+", " ").Trim();
            if (plain.Length <= 160) return plain;
            // Keep the words around "real" when the sentence runs on.
            int at = Real.Match(plain).Index, from = Math.Max(0, at - 60);
            return (from > 0 ? "…" : "") + plain.Substring(from, Math.Min(150, plain.Length - from)).Trim() + (from + 150 < plain.Length ? "…" : "");
        }
        return "";
    }

    public static (bool SaysReal, string NotRealWording) ReadRealBoneWording(string description)
    {
        string[] sentences = Regex.Split(description, "(?<=[.!?])\\s+");
        string doubtful = "";
        bool saysReal = false;
        foreach (string sentence in sentences)
        {
            // "A real skull, not a model" says real; do not read its second half as doubt.
            bool real = Real.IsMatch(sentence) && !Regex.IsMatch(sentence, "not\\s+(a\\s+)?real", RegexOptions.IgnoreCase);
            if (real) saysReal = true;
            else if (doubtful.Length == 0 && NotReal.IsMatch(sentence)) doubtful = sentence.Trim();
        }
        return (saysReal && doubtful.Length == 0, doubtful);
    }
}
