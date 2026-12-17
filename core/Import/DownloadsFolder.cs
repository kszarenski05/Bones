// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Bones.Core.Import;

/// <summary>
/// The project's downloads folder: one folder per author, each holding the
/// archives exactly as downloaded and a credits.txt with one credit line per
/// model.
/// </summary>
public static class DownloadsFolder
{
    public const string CreditsFileName = "credits.txt";

    public static string Root(string packDirectory) => Path.GetFullPath(Path.Combine(packDirectory, "..", "..", "downloads"));

    private static string Simplify(string s) => new(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

    /// <summary>The author's folder, reusing one that already exists under a slightly different spelling.</summary>
    public static string AuthorFolder(string downloadsRoot, string author)
    {
        string wanted = Simplify(author);
        if (wanted.Length == 0) wanted = "unknown";
        if (Directory.Exists(downloadsRoot))
        {
            string? existing = Directory.GetDirectories(downloadsRoot).FirstOrDefault(d => Simplify(Path.GetFileName(d)) == wanted);
            if (existing != null) return existing;
        }
        char[] invalid = Path.GetInvalidFileNameChars();
        string name = new string(author.Trim().Select(c => invalid.Contains(c) ? ' ' : c).ToArray()).Trim().TrimEnd('.');
        name = string.Join("_", name.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return Path.Combine(downloadsRoot, name.Length > 0 ? name : "unknown");
    }

    /// <summary>The author folder a file sits in, or empty if the file is not under the downloads folder.</summary>
    public static string AuthorFolderOf(string downloadsRoot, string file)
    {
        string relative = Path.GetRelativePath(Path.GetFullPath(downloadsRoot), Path.GetFullPath(file));
        if (relative.StartsWith("..") || Path.IsPathRooted(relative)) return "";
        string[] parts = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return parts.Length >= 2 ? Path.Combine(Path.GetFullPath(downloadsRoot), parts[0]) : "";
    }

    /// <summary>
    /// The newest archive named after a model ("human-femur.zip", or the
    /// "human-femur (1).zip" a browser makes for a second download) in the
    /// given folders. Empty if there is none.
    /// </summary>
    public static string FindArchive(string slug, IEnumerable<string> folders)
    {
        if (slug.Length == 0) return "";
        FileInfo? best = null;
        foreach (string folder in folders.Where(Directory.Exists))
        {
            foreach (FileInfo file in new DirectoryInfo(folder).EnumerateFiles(slug + "*.zip"))
            {
                string rest = Path.GetFileNameWithoutExtension(file.Name)[slug.Length..].Trim();
                bool exact = rest.Length == 0 || (rest.StartsWith('(') && rest.EndsWith(')') && rest[1..^1].All(char.IsDigit));
                if (exact && (best == null || file.LastWriteTimeUtc > best.LastWriteTimeUtc)) best = file;
            }
        }
        return best?.FullName ?? "";
    }

    /// <summary>
    /// Bring an archive into the author's folder if it is not already under
    /// the downloads folder. The file is copied, so the person's own copy is
    /// left where it was. Returns the archive's place in the project.
    /// </summary>
    public static string Place(string archive, string downloadsRoot, string authorFolder)
    {
        if (AuthorFolderOf(downloadsRoot, archive).Length > 0) return Path.GetFullPath(archive);
        Directory.CreateDirectory(authorFolder);
        string target = Path.Combine(authorFolder, Path.GetFileName(archive));
        long length = new FileInfo(archive).Length;
        for (int n = 2; File.Exists(target) && new FileInfo(target).Length != length; n++)
            target = Path.Combine(authorFolder, $"{Path.GetFileNameWithoutExtension(archive)}_{n}{Path.GetExtension(archive)}");
        if (!File.Exists(target))
        {
            string temporary = target + ".copying";
            File.Copy(archive, temporary, overwrite: true);
            File.Move(temporary, target, overwrite: true);
        }
        return target;
    }

    /// <summary>
    /// Add a model's credit line to the author's credits.txt, unless a line
    /// for that page is already there. Returns true if the file was changed.
    /// </summary>
    public static bool AddCredit(string authorFolder, string creditLine, string pageUrl)
    {
        if (creditLine.Trim().Length == 0 || authorFolder.Length == 0) return false;
        Directory.CreateDirectory(authorFolder);
        string file = Path.Combine(authorFolder, CreditsFileName);
        string existing = File.Exists(file) ? File.ReadAllText(file) : "";
        if (pageUrl.Length > 0 && existing.Contains(pageUrl, StringComparison.OrdinalIgnoreCase)) return false;
        if (existing.Contains(creditLine.Trim(), StringComparison.Ordinal)) return false;
        string separator = existing.Length == 0 || existing.EndsWith('\n') ? "" : "\n";
        File.WriteAllText(file, existing + separator + creditLine.Trim() + "\n");
        return true;
    }
}
