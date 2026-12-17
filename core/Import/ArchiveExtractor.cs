// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace Bones.Core.Import;

public sealed class ExtractResult
{
    /// <summary>The folder the archive was unpacked into.</summary>
    public string Folder { get; init; } = "";
    /// <summary>Scan files found inside (OBJ, PLY, STL), largest first.</summary>
    public List<string> ScanFiles { get; init; } = new();
    /// <summary>Kinds of file found that are not scans the importer can read, for example ".fbx".</summary>
    public List<string> OtherKinds { get; init; } = new();
    public int FilesWritten { get; set; }
    public int FilesAlreadyThere { get; set; }
    /// <summary>Files already there that differ from the archive's: left exactly as found, since they may have been worked on since they were unpacked.</summary>
    public int FilesKept { get; set; }
}

/// <summary>
/// Unpacks a downloaded .zip, including a zip inside a zip, into a folder
/// beside it named after the archive (as "Extract all" does in Windows), and
/// reports the scan files found. The archive itself is left as it is. A file
/// that is already there is never written over, whether or not it is the
/// same as the archive's: a model unpacked earlier may have been changed
/// since, or saved again with features in it.
/// </summary>
public static class ArchiveExtractor
{
    private const int MaxDepth = 3;
    private const int MaxFiles = 5000;
    private const long MaxBytes = 24L * 1024 * 1024 * 1024;

    public static bool IsArchive(string path) => Path.GetExtension(path).Equals(".zip", StringComparison.OrdinalIgnoreCase);

    /// <param name="into">The folder to unpack into, in place of the one beside the archive with its name.</param>
    public static ExtractResult Extract(string archive, Action<string>? progress = null, string? into = null)
    {
        if (!File.Exists(archive)) throw new FileNotFoundException("The archive could not be found: " + archive, archive);
        string folder = into ?? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(archive)) ?? "", Path.GetFileNameWithoutExtension(archive));
        ExtractResult result = new() { Folder = folder };
        long bytes = 0;
        int files = 0;
        Unpack(archive, folder, 1, result, progress, ref bytes, ref files);

        List<FileInfo> all = new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories).ToList();
        result.ScanFiles.AddRange(all.Where(f => ScanReader.CanRead(f.FullName)).OrderByDescending(f => f.Length).Select(f => f.FullName));
        result.OtherKinds.AddRange(all.Select(f => f.Extension.ToLowerInvariant())
            .Where(e => e.Length > 0 && e != ".zip" && !ScanReader.SupportedExtensions.Contains(e)).Distinct().OrderBy(e => e));
        return result;
    }

    private static void Unpack(string archive, string folder, int depth, ExtractResult result, Action<string>? progress, ref long bytes, ref int files)
    {
        string root = Path.GetFullPath(folder);
        string rootWithSeparator = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        List<string> inner = new();

        ZipArchive zip;
        try
        {
            zip = ZipFile.OpenRead(archive);
        }
        catch (InvalidDataException)
        {
            throw new InvalidDataException("This file is not a zip archive that can be read: " + Path.GetFileName(archive));
        }
        using (zip)
        {
            foreach (ZipArchiveEntry entry in zip.Entries)
            {
                if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\') || entry.Name.Length == 0) continue;

                // An archive must not be able to write outside its own folder.
                string target = Path.GetFullPath(Path.Combine(root, entry.FullName));
                if (!target.StartsWith(rootWithSeparator, StringComparison.Ordinal))
                    throw new InvalidDataException("The archive holds a file that would be written outside its folder. It was not unpacked.");

                if (++files > MaxFiles) throw new InvalidDataException("The archive holds more files than a scan download should. It was not unpacked.");
                bytes += entry.Length;
                if (bytes > MaxBytes) throw new InvalidDataException("The archive is larger than a scan download should be. It was not unpacked.");

                if (File.Exists(target))
                {
                    // Never written over: the same size is taken as already unpacked, any other as changed since and kept.
                    if (new FileInfo(target).Length == entry.Length) result.FilesAlreadyThere++;
                    else result.FilesKept++;
                }
                else
                {
                    progress?.Invoke("Unpacking " + entry.Name);
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    string temporary = target + ".unpacking";
                    entry.ExtractToFile(temporary, overwrite: true);
                    File.Move(temporary, target, overwrite: true);
                    result.FilesWritten++;
                }
                if (IsArchive(target)) inner.Add(target);
            }
        }

        if (depth >= MaxDepth) return;
        foreach (string archiveInside in inner)
        {
            string into = Path.Combine(Path.GetDirectoryName(archiveInside)!, Path.GetFileNameWithoutExtension(archiveInside));
            Unpack(archiveInside, into, depth + 1, result, progress, ref bytes, ref files);
        }
    }
}
