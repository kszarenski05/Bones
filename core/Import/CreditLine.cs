// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Bones.Core.Import;

/// <summary>
/// Reads the credit line a model page gives for copying, such as
///   "Humerus" (https://skfb.ly/abc) by A. Person is licensed under Creative Commons Attribution (http://creativecommons.org/licenses/by/4.0/).
/// and picks out the title, page address, author and licence.
/// </summary>
public sealed class CreditLine
{
    public string Text { get; private init; } = "";
    public string Title { get; private init; } = "";
    public string PageUrl { get; private init; } = "";
    public string Author { get; private init; } = "";
    /// <summary>Short licence name such as "CC BY 4.0", or the licence wording as written.</summary>
    public string Licence { get; private init; } = "";

    private static readonly Regex Standard = new(
        "^\\s*[\"“](?<title>.+?)[\"”]\\s*\\((?<url>https?://[^\\s)]+)\\)\\s+by\\s+(?<author>.+?)\\s+is\\s+licensed\\s+under\\s+(?<licence>.+?)\\s*$",
        RegexOptions.IgnoreCase | RegexOptions.Singleline);
    private static readonly Regex AnyUrl = new("https?://[^\\s)\"<>]+", RegexOptions.IgnoreCase);
    private static readonly Regex LicenceUrl = new(
        "creativecommons\\.org/(?:licenses/(?<code>[a-z\\-]+)/(?<version>[0-9.]+)|publicdomain/(?<zero>zero|mark)/)", RegexOptions.IgnoreCase);

    public static CreditLine Parse(string text)
    {
        text = (text ?? "").Trim();
        string licenceUrlName = "";
        Match cc = LicenceUrl.Match(text);
        if (cc.Success)
        {
            licenceUrlName = cc.Groups["zero"].Success
                ? (cc.Groups["zero"].Value.Equals("zero", StringComparison.OrdinalIgnoreCase) ? "CC0" : "Public domain")
                : $"CC {cc.Groups["code"].Value.ToUpperInvariant()} {cc.Groups["version"].Value}";
        }

        Match match = Standard.Match(text);
        if (match.Success)
        {
            string wording = Regex.Replace(match.Groups["licence"].Value, "\\s*\\(https?://[^)]*\\)\\s*\\.?\\s*$", "").Trim().TrimEnd('.');
            return new CreditLine
            {
                Text = text,
                Title = match.Groups["title"].Value.Trim(),
                PageUrl = match.Groups["url"].Value,
                Author = match.Groups["author"].Value.Trim(),
                Licence = licenceUrlName.Length > 0 ? licenceUrlName : wording,
            };
        }

        // Not the usual wording: still pick out what can be recognised safely.
        string page = AnyUrl.Matches(text).Select(m => m.Value.TrimEnd('.', ',')).FirstOrDefault(u => !u.Contains("creativecommons.org", StringComparison.OrdinalIgnoreCase)) ?? "";
        return new CreditLine { Text = text, PageUrl = page, Licence = licenceUrlName };
    }

    /// <summary>
    /// Looks for a credits file beside the scan or up to three folders above
    /// it, and returns the line in it for this scan. Empty if there is no file,
    /// or if the file credits several models and none of them is clearly this one.
    /// </summary>
    public static string FindFor(string scanFile)
    {
        try
        {
            DirectoryInfo? folder = new FileInfo(scanFile).Directory;
            string scanName = Path.GetFileNameWithoutExtension(scanFile);
            List<string> folderNames = new();
            for (int level = 0; folder != null && level < 4; level++, folder = folder.Parent)
            {
                FileInfo? credits = folder.EnumerateFiles("*.txt")
                    .Where(f => f.Name.Contains("credit", StringComparison.OrdinalIgnoreCase)
                        || f.Name.Contains("licen", StringComparison.OrdinalIgnoreCase)
                        || f.Name.Contains("attribution", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(f => f.Name.Contains("credit", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                    .FirstOrDefault(f => f.Length is > 0 and < 100_000);
                if (credits != null)
                {
                    List<string> lines = File.ReadAllLines(credits.FullName).Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
                    if (lines.Count == 0) return "";
                    List<string> parsed = lines.Where(l => Parse(l).Title.Length > 0).ToList();
                    if (parsed.Count == 0) return string.Join(" ", lines);

                    // The line named like this scan or one of its folders is this scan's.
                    IEnumerable<string> hints = folderNames.Prepend(scanName).Select(Simplify).Where(h => h.Length > 2);
                    foreach (string hint in hints)
                    {
                        string? hit = parsed.FirstOrDefault(l =>
                        {
                            string title = Simplify(Parse(l).Title);
                            return title.Length > 2 && (hint.Contains(title) || title.Contains(hint));
                        });
                        if (hit != null) return hit;
                    }
                    // A single line that does not name this scan is still its line when the credits file
                    // can only be about one model: it sits beside the scan, or its folder holds one
                    // folder and no more. In an author's folder holding several models, one line
                    // credits one of them, and it is not for the others.
                    if (parsed.Count == 1 && (folderNames.Count == 0 || folder.EnumerateDirectories().Take(2).Count() <= 1)) return parsed[0];
                    // None of the lines is clearly for this scan. Crediting the wrong
                    // model would be worse than asking, so nothing is filled in.
                    return "";
                }
                folderNames.Add(folder.Name);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // A credits file that cannot be read is the same as none: the wizard asks instead.
        }
        return "";
    }

    private static string Simplify(string s) => new(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
}
