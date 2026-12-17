// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Bones.Core;
using Godot;

namespace Bones.Import;

/// <summary>
/// Small made-up shapes for the self-test of the importer: a box, a coloured
/// pyramid and a dense ball. They are test shapes, never shown as bones, and
/// they are only ever written to a temporary folder.
/// </summary>
public static class ImportFixtures
{
    /// <summary>A copy of a pack's records in a temporary project folder, with empty stand-ins for its scan files.</summary>
    public static string CopyPackRecords(ContentPack pack, string temporaryProject)
    {
        string copy = Path.Combine(temporaryProject, "packs", "human-adult");
        Directory.CreateDirectory(Path.Combine(copy, "strings"));
        foreach (string file in new[] { "pack.json", "bones.json", "groups.json", "specimens.json", "landmarks.json", "joints.json", "facts.json", Path.Combine("strings", "en.json") })
        {
            string from = Path.Combine(pack.Directory, file);
            if (File.Exists(from)) File.Copy(from, Path.Combine(copy, file));
        }
        // The generic skeleton comes too, whole: its file is checked against its model's own nodes.
        if (pack.Skeleton is { } skeleton && Directory.Exists(skeleton.Directory))
        {
            string to = Path.Combine(copy, GenericSkeleton.Folder);
            Directory.CreateDirectory(to);
            foreach (string file in Directory.GetFiles(skeleton.Directory)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        }
        // Every record the copied file holds gets its stand-in files, the generic models too when the pack in hand hides them (D-300).
        foreach (Specimen specimen in pack.Specimens.Concat(Bones.Core.Import.SpecimenStore.Read(copy)).GroupBy(s => s.Id).Select(g => g.First()))
        {
            foreach (string mesh in new[] { specimen.Meshes.Display, specimen.Meshes.Inspect }.Where(m => m.Length > 0))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(copy, mesh))!);
                File.WriteAllBytes(Path.Combine(copy, mesh), new byte[] { 0 });
            }
        }
        return copy;
    }

    /// <summary>
    /// A 2 x 2 x 2 box with a colour image, written as OBJ + MTL + PNG, with a
    /// credits file beside it. The image is wider than the importer's limit.
    /// </summary>
    public static string WriteTexturedBox(string folder, int imageWidth, int imageHeight)
    {
        Directory.CreateDirectory(folder);
        Image image = Image.CreateEmpty(imageWidth, imageHeight, false, Image.Format.Rgb8);
        image.Fill(new Color(0.8f, 0.7f, 0.5f));
        image.FillRect(new Rect2I(0, 0, imageWidth / 2, imageHeight / 2), new Color(0.2f, 0.4f, 0.9f));
        image.SavePng(Path.Combine(folder, "box.png"));

        File.WriteAllText(Path.Combine(folder, "box.mtl"), "newmtl box\nKd 0.5 0.5 0.5\nmap_Kd box.png\n");
        File.WriteAllText(Path.Combine(folder, "box.obj"),
            "mtllib box.mtl\nusemtl box\n"
            + "v 0 0 0\nv 2 0 0\nv 2 2 0\nv 0 2 0\nv 0 0 2\nv 2 0 2\nv 2 2 2\nv 0 2 2\n"
            + "vt 0 0\nvt 1 0\nvt 1 1\nvt 0 1\n"
            // Each face is listed counter-clockwise as seen from outside the box.
            + "f 1/1 4/2 3/3 2/4\nf 5/1 6/2 7/3 8/4\nf 1/1 2/2 6/3 5/4\nf 4/1 8/2 7/3 3/4\nf 1/1 5/2 8/3 4/4\nf 2/1 3/2 7/3 6/4\n");
        File.WriteAllText(Path.Combine(folder, "credits.txt"),
            "\"Test box\" (https://example.org/test-box) by Self Test is licensed under Creative Commons Attribution (http://creativecommons.org/licenses/by/4.0/).\n");
        return Path.Combine(folder, "box.obj");
    }

    /// <summary>A four-sided pyramid with a colour at each point, written as a text PLY file.</summary>
    public static string WriteColouredPyramid(string folder)
    {
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "pyramid.ply");
        File.WriteAllText(path,
            "ply\nformat ascii 1.0\nelement vertex 4\nproperty float x\nproperty float y\nproperty float z\n"
            + "property uchar red\nproperty uchar green\nproperty uchar blue\nelement face 4\nproperty list uchar int vertex_indices\nend_header\n"
            + "0 0 0 255 0 0\n30 0 0 0 255 0\n0 30 0 0 0 255\n0 0 30 255 255 255\n"
            + "3 0 2 1\n3 0 1 3\n3 0 3 2\n3 1 2 3\n");
        return path;
    }

    /// <summary>A ball of the given radius with about 2 x rings x rings triangles, written as a binary PLY file.</summary>
    public static string WriteDenseBall(string folder, int rings, float radius, out int triangles)
    {
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "ball.ply");
        int around = rings;
        int points = (rings + 1) * around;
        triangles = 2 * rings * around;

        using FileStream stream = File.Create(path);
        using BinaryWriter writer = new(stream);
        writer.Write(Encoding.ASCII.GetBytes(
            $"ply\nformat binary_little_endian 1.0\nelement vertex {points}\nproperty float x\nproperty float y\nproperty float z\n"
            + $"element face {triangles}\nproperty list uchar int vertex_indices\nend_header\n"));

        // Stop just short of the poles so that no triangle collapses to a line.
        for (int i = 0; i <= rings; i++)
        {
            double latitude = Math.PI * (0.002 + 0.996 * i / rings);
            for (int j = 0; j < around; j++)
            {
                double longitude = 2 * Math.PI * j / around;
                writer.Write((float)(radius * Math.Sin(latitude) * Math.Cos(longitude)));
                writer.Write((float)(radius * Math.Cos(latitude)));
                writer.Write((float)(radius * Math.Sin(latitude) * Math.Sin(longitude)));
            }
        }
        for (int i = 0; i < rings; i++)
        {
            for (int j = 0; j < around; j++)
            {
                int a = i * around + j, b = i * around + (j + 1) % around;
                int c = a + around, d = b + around;
                // Counter-clockwise as seen from outside the ball.
                writer.Write((byte)3); writer.Write(a); writer.Write(b); writer.Write(c);
                writer.Write((byte)3); writer.Write(b); writer.Write(d); writer.Write(c);
            }
        }
        return path;
    }

    /// <summary>
    /// A download shaped like a real one from a model site: "<slug>.zip"
    /// holding "source/<inner name>.zip", which holds the given files.
    /// </summary>
    public static string WriteDownload(string folder, string slug, string innerName, IEnumerable<string> files)
    {
        Directory.CreateDirectory(folder);
        using MemoryStream innerBytes = new();
        using (ZipArchive inner = new(innerBytes, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (string file in files) inner.CreateEntryFromFile(file, Path.GetFileName(file));
        }
        string path = Path.Combine(folder, slug + ".zip");
        if (File.Exists(path)) File.Delete(path);
        using ZipArchive outer = ZipFile.Open(path, ZipArchiveMode.Create);
        using Stream entry = outer.CreateEntry($"source/{innerName}.zip").Open();
        innerBytes.Position = 0;
        innerBytes.CopyTo(entry);
        return path;
    }

    /// <summary>Stands in for the internet in the self-test: answers each address from a table, and nothing else.</summary>
    public sealed class FakeWeb : HttpMessageHandler
    {
        public readonly Dictionary<string, string> Pages = new();
        public readonly Dictionary<string, byte[]> Files = new();
        /// <summary>The sign-in sent with each request, by address; empty when none was sent.</summary>
        public readonly Dictionary<string, string> SignIn = new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            SignIn[request.RequestUri!.ToString()] = request.Headers.TryGetValues("Authorization", out IEnumerable<string>? sent) ? string.Join(",", sent) : "";
            if (Files.TryGetValue(request.RequestUri!.ToString(), out byte[]? file))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(file), RequestMessage = request });
            bool known = Pages.TryGetValue(request.RequestUri!.ToString(), out string? body);
            return Task.FromResult(new HttpResponseMessage(known ? HttpStatusCode.OK : HttpStatusCode.NotFound)
            {
                Content = new StringContent(known ? body! : "{\"detail\":\"Not found.\"}"),
                RequestMessage = request,
            });
        }
    }

    /// <summary>Where the stand-in internet keeps a model page's picture at a given width.</summary>
    public static string PictureAddress(string uid, int width) => $"https://media.sketchfab.com/models/{uid}/thumbnails/{width}.png";

    /// <summary>Adds a made-up model page to the stand-in internet and returns its page address.</summary>
    public static string AddModelPage(FakeWeb web, string uid, string slug, string title, string author, string description,
        string licenceSlug, string licenceFullName, string licenceUrl, int triangles, params string[] tags)
    {
        string page = $"https://sketchfab.com/3d-models/{slug}-{uid}";
        web.Pages["https://api.sketchfab.com/v3/models/" + uid] = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["uid"] = uid, ["name"] = title, ["viewerUrl"] = page, ["description"] = description, ["faceCount"] = triangles, ["vertexCount"] = triangles / 2,
            ["isDownloadable"] = true, ["publishedAt"] = "2020-01-02T03:04:05.000000",
            ["user"] = new Dictionary<string, object?> { ["username"] = "selftester", ["displayName"] = author },
            ["license"] = new Dictionary<string, object?> { ["slug"] = licenceSlug, ["label"] = licenceFullName, ["fullName"] = licenceFullName, ["url"] = licenceUrl, ["requirements"] = "" },
            ["tags"] = tags.Select(t => new Dictionary<string, object?> { ["name"] = t, ["slug"] = t }).ToArray(),
            ["thumbnails"] = new Dictionary<string, object?>
            {
                ["images"] = new[] { 1920, 448, 64 }.Select(width => new Dictionary<string, object?>
                    { ["uid"] = "t" + width, ["width"] = width, ["height"] = width * 9 / 16, ["size"] = 1000, ["url"] = PictureAddress(uid, width) }).ToArray(),
            },
        });
        return page;
    }
}
