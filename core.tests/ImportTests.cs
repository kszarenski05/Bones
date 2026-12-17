// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Bones.Core;
using Bones.Core.Import;
using Bones.Core.Library;
using Bones.Core.Import.Sources;
using static Bones.Core.Tests.Program;

namespace Bones.Core.Tests;

/// <summary>Checks for the scan importer: file readers, the rules, and the record store.</summary>
public static class ImportTests
{
    public static void Run(ContentPack pack)
    {
        string temp = Path.Combine(Path.GetTempPath(), "bones-import-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            Readers(temp);
            Operations();
            Rules(pack, temp);
            Store(pack, temp);
            Credits(temp);
            PackFile(temp);
            Gltf(temp);
            Deviation();
            Pipeline(pack, temp);
            Archives(temp);
            Downloads(temp);
            Sketchfab();
            DownloadService(temp);
            Library(pack, temp);
            Pages(pack);
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }

    private static bool Near(float a, float b) => Math.Abs(a - b) < 1e-5f;

    private static void Readers(string temp)
    {
        // ---- OBJ: a textured square made of one four-sided face.
        File.WriteAllText(Path.Combine(temp, "square.mtl"), "newmtl m\nKd 0.5 0.5 1.0\nmap_Kd square tex.png\n");
        File.WriteAllBytes(Path.Combine(temp, "square tex.png"), new byte[] { 1, 2, 3 });
        File.WriteAllText(Path.Combine(temp, "square.obj"),
            "# test\nmtllib square.mtl\nv 0 0 0\nv 10 0 0\nv 10 10 0\nv 0 10 0\nvt 0 0\nvt 1 0\nvt 1 1\nvt 0 1\nvn 0 0 1\nusemtl m\nf 1/1/1 2/2/1 3/3/1 4/4/1\n");
        ScanMesh square = ScanReader.Read(Path.Combine(temp, "square.obj"));
        Equal("OBJ: a four-sided face becomes two triangles", 2, square.TriangleCount);
        Equal("OBJ: shared corners are not repeated", 4, square.VertexCount);
        Check("OBJ: texture coordinates are read", square.Uvs != null && Near(square.Uvs[4], 1f) && Near(square.Uvs[5], 1f));
        Check("OBJ: normals are read from the file", square.Normals != null && Near(square.Normals[2], 1f));
        Equal("OBJ: the colour image named in the material file is found, spaces and all",
            Path.Combine(temp, "square tex.png"), square.TexturePath);
        Check("OBJ: largest dimension is in file units", Near(square.LargestDimension(), 10f));

        // ---- OBJ: indices counted from the end, no texture, a five-sided face.
        File.WriteAllText(Path.Combine(temp, "fan.obj"),
            "v 0 0 0\nv 1 0 0\nv 2 1 0\nv 1 2 0\nv 0 1 0\nvn 0 0 1\nf -5//-1 -4//-1 -3//-1 -2//-1 -1//-1\n");
        ScanMesh fan = ScanReader.Read(Path.Combine(temp, "fan.obj"));
        Equal("OBJ: a five-sided face becomes three triangles", 3, fan.TriangleCount);
        Check("OBJ: numbers counted from the end are understood", fan.VertexCount == 5 && fan.Normals != null && fan.Uvs == null);

        // Two triangles sharing an edge, written the way many scan programs do: a new
        // texture coordinate entry for every corner, even where the values repeat.
        File.WriteAllText(Path.Combine(temp, "repeats.obj"),
            "v 0 0 0\nv 1 0 0\nv 1 1 0\nv 0 1 0\n"
            + "vt 0 0\nvt 1 0\nvt 1 1\nvt 0 0\nvt 1 1\nvt 0 1\n"
            + "f 1/1 2/2 3/3\nf 1/4 3/5 4/6\n");
        ScanMesh repeats = ScanReader.Read(Path.Combine(temp, "repeats.obj"));
        Equal("OBJ: corners with the same values are one point, however the file numbers them", 4, repeats.VertexCount);
        // The same point with two different texture coordinates is a seam and must stay two.
        File.WriteAllText(Path.Combine(temp, "seam.obj"),
            "v 0 0 0\nv 1 0 0\nv 1 1 0\nv 0 1 0\nvt 0 0\nvt 1 0\nvt 1 1\nvt 0.5 0.5\nvt 0.6 0.6\nvt 0 1\nf 1/1 2/2 3/3\nf 1/4 3/5 4/6\n");
        Equal("OBJ: a point with two different texture coordinates stays two (a seam in the colour image)", 6,
            ScanReader.Read(Path.Combine(temp, "seam.obj")).VertexCount);

        File.WriteAllText(Path.Combine(temp, "bad.obj"), "v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 9\n");
        Check("OBJ: a face naming a missing point is refused with a clear message",
            Throws<InvalidDataException>(() => ScanReader.Read(Path.Combine(temp, "bad.obj"))));

        // ---- PLY as text, with colour and a four-sided face.
        File.WriteAllText(Path.Combine(temp, "text.ply"),
            "ply\nformat ascii 1.0\ncomment made for a test\nelement vertex 4\nproperty float x\nproperty float y\nproperty float z\n"
            + "property uchar red\nproperty uchar green\nproperty uchar blue\nelement face 1\nproperty list uchar int vertex_indices\nend_header\n"
            + "0 0 0 255 0 0\n5 0 0 0 255 0\n5 5 0 0 0 255\n0 5 0 10 20 30\n4 0 1 2 3\n");
        ScanMesh textPly = ScanReader.Read(Path.Combine(temp, "text.ply"));
        Check("PLY text: points and triangles", textPly.VertexCount == 4 && textPly.TriangleCount == 2);
        Check("PLY text: colours", textPly.Colors != null && textPly.Colors[0] == 255 && textPly.Colors[13] == 20 && textPly.Colors[15] == 255);

        // ---- PLY as binary, both byte orders, with an extra element to skip.
        foreach (bool big in new[] { false, true })
        {
            string name = big ? "big.ply" : "little.ply";
            using (FileStream stream = File.Create(Path.Combine(temp, name)))
            {
                string header = $"ply\nformat {(big ? "binary_big_endian" : "binary_little_endian")} 1.0\nelement vertex 3\nproperty double x\nproperty double y\nproperty double z\n"
                    + "property float nx\nproperty float ny\nproperty float nz\nelement note 1\nproperty short code\nelement face 1\n"
                    + "property list uchar uint vertex_index\nproperty uchar flags\nend_header\n";
                stream.Write(Encoding.ASCII.GetBytes(header));
                double[][] points = { new[] { 0.0, 0, 0 }, new[] { 2.5, 0, 0 }, new[] { 0, 2.5, 0 } };
                byte[] b8 = new byte[8], b4 = new byte[4], b2 = new byte[2];
                foreach (double[] point in points)
                {
                    foreach (double value in point)
                    {
                        if (big) BinaryPrimitives.WriteDoubleBigEndian(b8, value); else BinaryPrimitives.WriteDoubleLittleEndian(b8, value);
                        stream.Write(b8);
                    }
                    foreach (float value in new[] { 0f, 0f, 1f })
                    {
                        if (big) BinaryPrimitives.WriteSingleBigEndian(b4, value); else BinaryPrimitives.WriteSingleLittleEndian(b4, value);
                        stream.Write(b4);
                    }
                }
                if (big) BinaryPrimitives.WriteInt16BigEndian(b2, 7); else BinaryPrimitives.WriteInt16LittleEndian(b2, 7);
                stream.Write(b2);
                stream.WriteByte(3);
                foreach (uint index in new uint[] { 0, 1, 2 })
                {
                    if (big) BinaryPrimitives.WriteUInt32BigEndian(b4, index); else BinaryPrimitives.WriteUInt32LittleEndian(b4, index);
                    stream.Write(b4);
                }
                stream.WriteByte(0);
            }
            ScanMesh binary = ScanReader.Read(Path.Combine(temp, name));
            Check($"PLY binary ({(big ? "big" : "little")}-endian): points, normals and triangle, skipping other data",
                binary.VertexCount == 3 && binary.TriangleCount == 1 && Near(binary.Positions[3], 2.5f)
                && binary.Normals != null && Near(binary.Normals[8], 1f) && binary.Indices.SequenceEqual(new[] { 0, 1, 2 }));
        }

        File.WriteAllText(Path.Combine(temp, "notply.ply"), "hello");
        Check("PLY: a file that is not PLY is refused", Throws<InvalidDataException>(() => ScanReader.Read(Path.Combine(temp, "notply.ply"))));

        // ---- STL as text and as binary: two triangles sharing an edge.
        float[][] tris =
        {
            new[] { 0f, 0, 0, 1, 0, 0, 1, 1, 0 },
            new[] { 0f, 0, 0, 1, 1, 0, 0, 1, 0 },
        };
        StringBuilder stl = new("solid test\n");
        foreach (float[] t in tris)
        {
            stl.Append("facet normal 0 0 1\nouter loop\n");
            for (int k = 0; k < 3; k++) stl.Append($"vertex {t[k * 3]} {t[k * 3 + 1]} {t[k * 3 + 2]}\n");
            stl.Append("endloop\nendfacet\n");
        }
        stl.Append("endsolid test\n");
        File.WriteAllText(Path.Combine(temp, "text.stl"), stl.ToString());
        ScanMesh textStl = ScanReader.Read(Path.Combine(temp, "text.stl"));
        Check("STL text: repeated points are joined", textStl.TriangleCount == 2 && textStl.VertexCount == 4);

        using (FileStream stream = File.Create(Path.Combine(temp, "binary.stl")))
        {
            stream.Write(new byte[80]);
            byte[] b4 = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(b4, (uint)tris.Length);
            stream.Write(b4);
            foreach (float[] t in tris)
            {
                stream.Write(new byte[12]);
                foreach (float value in t)
                {
                    BinaryPrimitives.WriteSingleLittleEndian(b4, value);
                    stream.Write(b4);
                }
                stream.Write(new byte[2]);
            }
        }
        ScanMesh binaryStl = ScanReader.Read(Path.Combine(temp, "binary.stl"));
        Check("STL binary: repeated points are joined", binaryStl.TriangleCount == 2 && binaryStl.VertexCount == 4);

        Check("an unsupported file type is refused", Throws<NotSupportedException>(() =>
        {
            File.WriteAllText(Path.Combine(temp, "scan.xyz"), "0 0 0");
            ScanReader.Read(Path.Combine(temp, "scan.xyz"));
        }));
        Check("a missing file is reported", Throws<FileNotFoundException>(() => ScanReader.Read(Path.Combine(temp, "none.obj"))));
    }

    private static void Operations()
    {
        // A flat square split along a texture seam: two vertices share each seam position.
        ScanMesh mesh = new()
        {
            Positions = new float[] { 0, 0, 0, 1, 0, 0, 1, 1, 0, 0, 0, 0, 1, 1, 0, 0, 1, 0 },
            Uvs = new float[] { 0, 0, 1, 0, 1, 1, 0.5f, 0.5f, 0.6f, 0.6f, 0, 1 },
            Indices = new[] { 0, 1, 2, 3, 4, 5 },
        };
        MeshOps.ComputeNormals(mesh);
        Check("normals: computed from the triangles, pointing out of a counter-clockwise face",
            mesh.Normals != null && Enumerable.Range(0, 6).All(i => Near(mesh.Normals[i * 3 + 2], 1f) && Near(mesh.Normals[i * 3], 0f)));

        // Two faces of a box meeting at an edge: the shared edge gets the average direction.
        ScanMesh corner = new()
        {
            Positions = new float[] { 0, 0, 0, 1, 0, 0, 1, 1, 0, 0, 1, 0, 0, 0, -1, 0, 1, -1 },
            Indices = new[] { 0, 1, 2, 0, 2, 3, 0, 3, 5, 0, 5, 4 },
        };
        MeshOps.ComputeNormals(corner);
        Check("normals: a point on an edge between two faces leans toward both",
            corner.Normals![2] > 0.5f && corner.Normals[0] < -0.5f && Near(corner.Normals[1], 0f));

        MeshOps.Scale(corner, 10.0);
        Check("units: scaling multiplies every coordinate", Near(corner.Positions[3], 10f) && Near(corner.Positions[14], -10f));

        ScanMesh fewer = MeshOps.WithTriangles(corner, new[] { 0, 3, 5 });
        Check("reduction: unused points are dropped and the kept ones do not move",
            fewer.VertexCount == 3 && fewer.TriangleCount == 1 && Near(fewer.Positions[4], 10f) && Near(fewer.Positions[8], -10f)
            && fewer.Normals != null && fewer.Normals.Length == 9);
    }

    private static void Rules(ContentPack pack, string temp)
    {
        Check("licence: CC BY 4.0 is allowed", ImportRules.CheckLicence("CC BY 4.0", false).Allowed);
        Check("licence: CC0 is allowed", ImportRules.CheckLicence("CC0 / public domain", false).Allowed);
        Check("licence: Creative Commons Attribution is allowed", ImportRules.CheckLicence("Creative Commons Attribution", false).Allowed);
        Check("licence: share-alike is allowed with a warning",
            ImportRules.CheckLicence("CC BY-SA 4.0", false) is { Allowed: true, Message.Length: > 0 });
        Check("licence: non-commercial is refused", !ImportRules.CheckLicence("CC BY-NC 4.0", false).Allowed);
        Check("licence: no-derivatives is refused", !ImportRules.CheckLicence("CC Attribution-NoDerivs", false).Allowed);
        Check("licence: NC-ND is refused", !ImportRules.CheckLicence("CC BY-NC-ND 4.0", false).Allowed);
        Check("licence: NonCommercial spelled out is refused", !ImportRules.CheckLicence("CC Attribution-NonCommercial", false).Allowed);
        Check("licence: refused licences pass with written permission", ImportRules.CheckLicence("CC BY-NC-ND 4.0", true).Allowed);
        Check("licence: an empty licence is refused", !ImportRules.CheckLicence("  ", false).Allowed);

        Check("units: mm, cm, m and inches convert to millimetres",
            ImportRules.MillimetresPer("mm") == 1.0 && ImportRules.MillimetresPer("cm") == 10.0
            && ImportRules.MillimetresPer("m") == 1000.0 && ImportRules.MillimetresPer("in") == 25.4);
        Check("units: an unknown unit is not guessed", ImportRules.MillimetresPer("furlongs") == 0.0);

        Equal("id: built from the bone and the source", "femur_l_example_university", ImportRules.MakeSpecimenId("femur_l", "Example University", Array.Empty<string>()));
        Equal("id: a second scan from the same source gets a number", "femur_l_example_university_2",
            ImportRules.MakeSpecimenId("femur_l", "Example University", new[] { "femur_l_example_university" }));
        Check("id: long source names are cut short", ImportRules.MakeSpecimenId("vomer", new string('a', 80), Array.Empty<string>()).Length <= "vomer_".Length + 24);

        string scan = Path.Combine(temp, "square.obj");
        ImportRequest good = new()
        {
            ScanFile = scan, BoneId = "femur_l", Source = "Example University", Licence = "CC BY 4.0", LicenceConfirmed = true, RealBoneConfirmed = true,
            Attribution = "\"Femur\" by Example University, CC BY 4.0", Method = "CT", Units = "mm",
        };
        Check("rules: a complete request has no problems", ImportRules.Problems(good, pack).Count == 0);
        Check("rules: an empty request lists what is missing", ImportRules.Problems(new ImportRequest(), pack).Count >= 6);
        Check("rules: the licence must be confirmed",
            ImportRules.Problems(new ImportRequest { ScanFile = scan, BoneId = "femur_l", Source = "S", Licence = "CC BY 4.0", RealBoneConfirmed = true, Attribution = "A", Method = "CT", Units = "mm" }, pack).Count == 1);
        good.RealBoneConfirmed = false;
        Check("rules: the scan must be confirmed as a real bone", ImportRules.Problems(good, pack).Count == 1);
        good.RealBoneConfirmed = true;
        good.Kind = SpecimenKind.Juvenile;
        Check("rules: a juvenile scan needs a stated age", ImportRules.Problems(good, pack).Count == 1);
        good.Age = "about 8 years";
        Check("rules: a juvenile scan with an age passes", ImportRules.Problems(good, pack).Count == 0);
        good.Kind = SpecimenKind.Pathological;
        good.Condition = ImportRules.NotStated;
        Check("rules: 'not stated' does not count as a condition", ImportRules.Problems(good, pack).Count == 1);
        good.Condition = "healed fracture";
        good.Licence = "CC BY-NC 4.0";
        Check("rules: a non-commercial licence blocks the import", ImportRules.Problems(good, pack).Count == 1);
        good.BoneId = "no_such_bone";
        good.Licence = "CC BY 4.0";
        Check("rules: an unknown bone blocks the import", ImportRules.Problems(good, pack).Count == 1);
    }

    private static void Store(ContentPack pack, string temp)
    {
        // Work on a copy of the real pack so the real records are never touched by a test.
        string copy = Path.Combine(temp, "pack-copy");
        Directory.CreateDirectory(Path.Combine(copy, "strings"));
        foreach (string name in new[] { "pack.json", "bones.json", "groups.json", "specimens.json", "landmarks.json", "joints.json", "facts.json", Path.Combine("strings", "en.json") })
        {
            if (File.Exists(Path.Combine(pack.Directory, name))) File.Copy(Path.Combine(pack.Directory, name), Path.Combine(copy, name));
        }
        foreach (Specimen existing in pack.Specimens)
        {
            foreach (string mesh in new[] { existing.Meshes.Display, existing.Meshes.Inspect }.Where(m => m.Length > 0))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(copy, mesh))!);
                File.WriteAllBytes(Path.Combine(copy, mesh), new byte[] { 0 });
            }
        }

        List<Specimen> before = SpecimenStore.Read(copy);
        ImportRequest request = new()
        {
            ScanFile = Path.Combine(temp, "square.obj"), BoneId = "vomer", Kind = SpecimenKind.Pathological, Condition = "healed fracture",
            Source = "Example \"Quoted\" University", PageUrl = "https://example.org/a?b=1&c=2", Licence = "CC BY 4.0", LicenceConfirmed = true,
            Attribution = "\"Vomer\" (https://example.org) by Example is licensed under CC BY 4.0.", Method = "micro-CT", Units = "cm",
            ReviewNote = "side not relevant", Downloaded = "2026-11-28",
        };
        string id = ImportRules.MakeSpecimenId(request.BoneId, request.Source, before.Select(s => s.Id));
        string meshPath = $"specimens/{id}/display.glb";
        Directory.CreateDirectory(Path.Combine(copy, "specimens", id));
        File.WriteAllBytes(Path.Combine(copy, meshPath), new byte[] { 0 });
        SpecimenStore.Append(copy, ImportRules.ToSpecimen(request, id, meshPath, "2 triangles", new[] { "Units converted." }));

        LoadResult reloaded = PackLoader.Load(copy);
        foreach (PackIssue issue in reloaded.Issues.Where(i => i.Severity == IssueSeverity.Error)) Console.WriteLine("  " + issue);
        Check("store: the pack still loads without errors after an import", reloaded.Pack != null && !reloaded.HasErrors);
        Equal("store: one record was added", before.Count + 1, reloaded.Pack!.Specimens.Count);
        Check("store: earlier records are kept word for word", before.All(old =>
            reloaded.Pack.Specimens.FirstOrDefault(s => s.Id == old.Id) is { } now
            && now.Provenance.Attribution == old.Provenance.Attribution && now.Review == old.Review
            && now.Meshes.Display == old.Meshes.Display && now.Kind == old.Kind && now.Provenance.Notes == old.Provenance.Notes));
        Specimen added = reloaded.Pack.Specimens.First(s => s.Id == id);
        Check("store: the new record carries what was entered",
            added.Bone == "vomer" && added.Kind == SpecimenKind.Pathological && added.Condition == "healed fracture"
            && added.Age == ImportRules.NotStated && added.Individual == "unknown"
            && added.Provenance.Source == request.Source && added.Provenance.PageUrl == request.PageUrl
            && added.Provenance.Units.Contains("converted from cm") && added.Review == "side not relevant");
        string written = File.ReadAllText(Path.Combine(copy, "specimens.json"));
        Check("store: the file stays readable (quotes and addresses are not mangled)",
            written.Contains("https://example.org/a?b=1&c=2") && written.Contains("\"kind\": \"pathological\"") && !written.Contains("\\u0026"));
        Check("store: no temporary file is left behind", !File.Exists(Path.Combine(copy, "specimens.json.writing")));

        // Re-filing a scan under another bone changes that one field and nothing else.
        string beforeRefile = File.ReadAllText(Path.Combine(copy, "specimens.json"));
        Specimen first = before[0];
        string partner = pack.MirrorOf(pack.BoneById(first.Bone)!)?.Id ?? first.Bone;
        Check("store: a scan can be filed under its bone's partner on the other side",
            SpecimenStore.SetBone(copy, first.Id, partner) && PackLoader.Load(copy).Pack!.Specimens.First(s => s.Id == first.Id).Bone == partner);
        Check("store: re-filing changes only that one entry",
            File.ReadAllText(Path.Combine(copy, "specimens.json")) == ReplaceFirst(beforeRefile, $"\"bone\": \"{first.Bone}\"", $"\"bone\": \"{partner}\""));
        Check("store: re-filing a scan that is not there does nothing", !SpecimenStore.SetBone(copy, "no_such_scan", partner));

        // Removing a scan: its record and its own folder go; everything else stays.
        string removeCopy = Path.Combine(temp, "pack-remove");
        Directory.CreateDirectory(Path.Combine(removeCopy, "specimens", "going"));
        Directory.CreateDirectory(Path.Combine(removeCopy, "specimens", "staying"));
        File.WriteAllText(Path.Combine(removeCopy, "specimens", "going", "display.glb"), "x");
        File.WriteAllText(Path.Combine(removeCopy, "specimens", "going", "model.json"), "{}");
        File.WriteAllText(Path.Combine(removeCopy, "specimens", "staying", "display.glb"), "y");
        File.WriteAllText(Path.Combine(removeCopy, "outside.txt"), "z");
        File.WriteAllText(Path.Combine(removeCopy, "specimens.json"),
            "{\"specimens\":[{\"id\":\"staying\",\"bone\":\"femur_l\",\"note\":\"kept as written\"},{\"id\":\"going\",\"bone\":\"c1_atlas\"},{\"id\":\"../outside.txt\",\"bone\":\"c2_axis\"}]}");
        bool removed = SpecimenStore.Remove(removeCopy, "going");
        string after = File.ReadAllText(Path.Combine(removeCopy, "specimens.json"));
        Check("store: removing a scan takes its record out of the list and deletes its own folder",
            removed && !after.Contains("going") && !Directory.Exists(Path.Combine(removeCopy, "specimens", "going")));
        Check("store: every other scan's record and files are left as they were",
            after.Contains("kept as written") && File.Exists(Path.Combine(removeCopy, "specimens", "staying", "display.glb")));
        Check("store: removing a scan that is not there does nothing", !SpecimenStore.Remove(removeCopy, "no_such_scan") && !SpecimenStore.Remove(removeCopy, ""));
        Check("store: a record whose id points outside the scans folder loses its record only; no file elsewhere is deleted",
            SpecimenStore.Remove(removeCopy, "../outside.txt") && File.Exists(Path.Combine(removeCopy, "outside.txt")) && Directory.Exists(Path.Combine(removeCopy, "specimens", "staying")));
        SpecimenStore.SetBone(copy, first.Id, first.Bone);
    }

    private static void Credits(string temp)
    {
        CreditLine line = CreditLine.Parse("\"Right Os Coxa\" (https://skfb.ly/abcDE) by Example Lab is licensed under Creative Commons Attribution (http://creativecommons.org/licenses/by/4.0/).");
        Check("credit line: title, address, author and licence are picked out",
            line.Title == "Right Os Coxa" && line.PageUrl == "https://skfb.ly/abcDE" && line.Author == "Example Lab" && line.Licence == "CC BY 4.0");
        Equal("credit line: non-commercial is recognised from the licence address", "CC BY-NC 4.0",
            CreditLine.Parse("\"X\" (https://example.org/x) by A is licensed under Creative Commons Attribution-NonCommercial (http://creativecommons.org/licenses/by-nc/4.0/).").Licence);
        Equal("credit line: CC0 is recognised", "CC0",
            CreditLine.Parse("\"X\" (https://example.org/x) by A is licensed under CC0 Public Domain (http://creativecommons.org/publicdomain/zero/1.0/).").Licence);
        Check("credit line: a title with brackets in it is kept whole",
            CreditLine.Parse("\"Zygomatic bone (micro-CT)\" (https://skfb.ly/owxqG) by Edgars Edelmers is licensed under Creative Commons Attribution (http://creativecommons.org/licenses/by/4.0/).")
                is { Title: "Zygomatic bone (micro-CT)", Author: "Edgars Edelmers", Licence: "CC BY 4.0" });
        CreditLine loose = CreditLine.Parse("Scan from https://example.org/bones/12, thanks to the lab.");
        Check("credit line: other wording gives the address and guesses nothing else",
            loose.PageUrl == "https://example.org/bones/12" && loose.Author == "" && loose.Licence == "" && loose.Title == "");
        Check("credit line: empty text gives nothing", CreditLine.Parse("") is { Title: "", PageUrl: "", Licence: "" });

        string author = Path.Combine(temp, "downloads", "Some_Author");
        string model = Path.Combine(author, "left-femur", "source");
        Directory.CreateDirectory(model);
        File.WriteAllText(Path.Combine(model, "Femur.obj"), "v 0 0 0\n");
        File.WriteAllText(Path.Combine(author, "credits.txt"),
            "\"Skull\" (https://example.org/skull) by Some Author is licensed under Creative Commons Attribution (http://creativecommons.org/licenses/by/4.0/).\n\n"
            + "\"Left femur\" (https://example.org/femur) by Some Author is licensed under Creative Commons Attribution (http://creativecommons.org/licenses/by/4.0/).\n");
        Check("credits file: found in a folder above the scan, and the line for this model is chosen",
            CreditLine.Parse(CreditLine.FindFor(Path.Combine(model, "Femur.obj"))).PageUrl == "https://example.org/femur");
        Equal("credits file: none nearby gives nothing", "", CreditLine.FindFor(Path.Combine(temp, "square.obj")));

        // One author's file crediting several models, with a note line that is not a credit.
        // A scan whose model is not credited there gets nothing, never another model's credit.
        string shared = Path.Combine(temp, "downloads", "One_Author");
        foreach (string folder in new[] { "human-calcaneus", "human-pelvis", "human-pelvic-bone", "human-atlas-c1-vertebra" })
            Directory.CreateDirectory(Path.Combine(shared, folder, "source"));
        File.WriteAllText(Path.Combine(shared, "credits.txt"),
            "A note for the reader, not a credit line.\n\n"
            + "\"Human Calcaneus\" (https://example.org/calcaneus) by One Author is licensed under Creative Commons Attribution (http://creativecommons.org/licenses/by/4.0/).\n"
            + "\"Human Pelvic Bone\" (https://example.org/pelvic-bone) by One Author is licensed under Creative Commons Attribution (http://creativecommons.org/licenses/by/4.0/).\n"
            + "\"Human Pelvis\" (https://example.org/pelvis) by One Author is licensed under Creative Commons Attribution (http://creativecommons.org/licenses/by/4.0/).\n");
        string For(string folder, string file) => CreditLine.Parse(CreditLine.FindFor(Path.Combine(shared, folder, "source", file))).PageUrl;
        Check("credits file: the model's folder name decides when the file name says something else",
            For("human-calcaneus", "Talus.stl") == "https://example.org/calcaneus"
            && For("human-pelvic-bone", "Hip HiRes_Mesh_58.stl") == "https://example.org/pelvic-bone");
        Equal("credits file: similar titles are told apart", "https://example.org/pelvis", For("human-pelvis", "Pelvis.stl"));
        Equal("credits file: a scan the file does not credit gets nothing, not another model's credit", "",
            CreditLine.FindFor(Path.Combine(shared, "human-atlas-c1-vertebra", "source", "Team 4 Atlas.stl")));
    }

    /// <summary>Reads a .glb back by hand: header, JSON part, and the size of the binary part.</summary>
    private static (System.Text.Json.JsonElement Json, byte[] Binary, bool WellFormed) ReadGlb(string path)
    {
        byte[] all = File.ReadAllBytes(path);
        uint magic = BitConverter.ToUInt32(all, 0), version = BitConverter.ToUInt32(all, 4), total = BitConverter.ToUInt32(all, 8);
        int jsonLength = (int)BitConverter.ToUInt32(all, 12);
        uint jsonType = BitConverter.ToUInt32(all, 16);
        System.Text.Json.JsonElement json = System.Text.Json.JsonDocument.Parse(all.AsMemory(20, jsonLength)).RootElement;
        int binStart = 20 + jsonLength;
        int binLength = (int)BitConverter.ToUInt32(all, binStart);
        uint binType = BitConverter.ToUInt32(all, binStart + 4);
        bool ok = magic == 0x46546C67 && version == 2 && total == all.Length && jsonType == 0x4E4F534A && binType == 0x004E4942
            && jsonLength % 4 == 0 && binLength % 4 == 0 && binStart + 8 + binLength == all.Length;
        return (json, all.AsSpan(binStart + 8, binLength).ToArray(), ok);
    }

    /// <summary>The bytes of floats and whole numbers, as a glTF data file holds them.</summary>
    private static byte[] Bytes(params object[] values)
    {
        using MemoryStream stream = new();
        using BinaryWriter writer = new(stream);
        foreach (object value in values)
        {
            switch (value)
            {
                case float f: writer.Write(f); break;
                case ushort u: writer.Write(u); break;
                case byte b: writer.Write(b); break;
                case uint i: writer.Write(i); break;
            }
        }
        return stream.ToArray();
    }

    private static void Gltf(string temp)
    {
        string work = Path.Combine(temp, "gltf");
        Directory.CreateDirectory(work);

        // ---- A pack file written by the importer reads back as the same scan.
        ScanMesh square = ScanReader.Read(Path.Combine(temp, "square.obj"));
        byte[] png = { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3, 4, 5 };
        GlbWriter.Write(Path.Combine(work, "square.glb"), square, "square", png, "image/png");
        ScanMesh back = ScanReader.Read(Path.Combine(work, "square.glb"));
        Check("GLB: points, triangles and normals read back exactly as written",
            back.Positions.SequenceEqual(square.Positions) && back.Indices.SequenceEqual(square.Indices) && back.Normals != null && back.Normals.SequenceEqual(square.Normals!));
        Check("GLB: texture coordinates come back with rows counted from the bottom again",
            back.Uvs != null && back.Uvs.Zip(square.Uvs!).All(p => Near(p.First, p.Second)));
        Check("GLB: the colour image held inside the file is written out, byte for byte, into a folder named after the file",
            back.TexturePath == Path.Combine(work, "square", "colour.png") && File.ReadAllBytes(back.TexturePath).SequenceEqual(png));

        ScanMesh coloured = ScanReader.Read(Path.Combine(temp, "text.ply"));
        MeshOps.ComputeNormals(coloured);
        GlbWriter.Write(Path.Combine(work, "coloured.glb"), coloured, "coloured");
        ScanMesh colouredBack = ScanReader.Read(Path.Combine(work, "coloured.glb"));
        Check("GLB: colour per point comes back as the screen values it started as",
            colouredBack.Colors != null && colouredBack.Colors.Length == coloured.Colors!.Length
            && colouredBack.Colors.Zip(coloured.Colors).All(p => Math.Abs(p.First - p.Second) <= 1) && colouredBack.Uvs == null && colouredBack.TexturePath.Length == 0);

        // ---- A .gltf with its data in a file beside it: one triangle, shown three times by three nodes.
        // Points and normals are interleaved (24 bytes to a point); the triangle's corners are numbered in 16 bits.
        byte[] data = Bytes(0f, 0f, 0f, 0f, 0f, 1f, 1f, 0f, 0f, 0f, 0f, 1f, 0f, 1f, 0f, 0f, 0f, 1f, (ushort)0, (ushort)1, (ushort)2, (ushort)0);
        File.WriteAllBytes(Path.Combine(work, "scene.bin"), data);
        const string head = "\"asset\":{\"version\":\"2.0\"},\"scene\":0,";
        const string tail = "\"meshes\":[{\"primitives\":[{\"attributes\":{\"POSITION\":0,\"NORMAL\":1},\"indices\":2}]}],"
            + "\"accessors\":[{\"bufferView\":0,\"componentType\":5126,\"count\":3,\"type\":\"VEC3\"},"
            + "{\"bufferView\":0,\"byteOffset\":12,\"componentType\":5126,\"count\":3,\"type\":\"VEC3\"},"
            + "{\"bufferView\":1,\"componentType\":5123,\"count\":3,\"type\":\"SCALAR\"}],"
            + "\"bufferViews\":[{\"buffer\":0,\"byteOffset\":0,\"byteLength\":72,\"byteStride\":24},{\"buffer\":0,\"byteOffset\":72,\"byteLength\":6}],";
        string Scene(string nodes, string buffer, string extra = "") => "{" + head + extra + nodes + tail + "\"buffers\":[" + buffer + "]}";
        const string threeNodes = "\"scenes\":[{\"nodes\":[0,2,3]}],\"nodes\":["
            + "{\"translation\":[10,0,0],\"children\":[1]},{\"scale\":[2,2,2],\"mesh\":0},"
            + "{\"matrix\":[-1,0,0,0, 0,1,0,0, 0,0,1,0, 0,0,0,1],\"mesh\":0},"
            + "{\"rotation\":[0.7071068,0,0,0.7071068],\"mesh\":0},{\"mesh\":0}],";
        File.WriteAllText(Path.Combine(work, "scene.gltf"), Scene(threeNodes, "{\"uri\":\"scene.bin\",\"byteLength\":78}"));
        ScanMesh placed = ScanReader.Read(Path.Combine(work, "scene.gltf"));
        bool At(int point, float x, float y, float z) => Near(placed.Positions[point * 3], x) && Near(placed.Positions[point * 3 + 1], y) && Near(placed.Positions[point * 3 + 2], z);
        bool Facing(int point, float x, float y, float z) => Near(placed.Normals![point * 3], x) && Near(placed.Normals[point * 3 + 1], y) && Near(placed.Normals[point * 3 + 2], z);
        Check("glTF: every mesh the scene shows is read and joined into one scan; a node outside the scene is left out", placed.TriangleCount == 3 && placed.VertexCount == 9);
        Check("glTF: a mesh is moved and scaled as its node and the node above it say", At(0, 10, 0, 0) && At(1, 12, 0, 0) && At(2, 10, 2, 0) && Facing(0, 0, 0, 1));
        Check("glTF: a node that turns a mesh inside out has its triangles turned back, so they still face outward",
            At(4, -1, 0, 0) && At(5, 0, 1, 0) && placed.Indices.Skip(3).Take(3).SequenceEqual(new[] { 3, 5, 4 }) && Facing(3, 0, 0, 1));
        Check("glTF: a node's rotation turns points and normals alike", At(8, 0, 0, 1) && Facing(6, 0, -1, 0) && placed.Indices.Skip(6).SequenceEqual(new[] { 6, 7, 8 }));

        string inline = "{\"uri\":\"data:application/octet-stream;base64," + Convert.ToBase64String(data) + "\",\"byteLength\":78}";
        const string oneNode = "\"scenes\":[{\"nodes\":[0]}],\"nodes\":[{\"mesh\":0}],";
        File.WriteAllText(Path.Combine(work, "inline.gltf"), Scene(oneNode, inline));
        ScanMesh inlined = ScanReader.Read(Path.Combine(work, "inline.gltf"));
        Check("glTF: data written into the file itself is read", inlined.TriangleCount == 1 && Near(inlined.Positions[3], 1f) && inlined.Uvs == null && inlined.Colors == null);

        File.WriteAllText(Path.Combine(work, "draco.gltf"), Scene(oneNode, inline, "\"extensionsRequired\":[\"KHR_draco_mesh_compression\"],"));
        Check("glTF: compressed geometry is refused with a reason, not misread", Throws<NotSupportedException>(() => ScanReader.Read(Path.Combine(work, "draco.gltf"))));
        File.WriteAllBytes(Path.Combine(temp, "outside.bin"), data);
        File.WriteAllText(Path.Combine(work, "escape.gltf"), Scene(oneNode, "{\"uri\":\"../outside.bin\",\"byteLength\":78}"));
        Check("glTF: a file may not reach for data outside its own folder", Throws<InvalidDataException>(() => ScanReader.Read(Path.Combine(work, "escape.gltf"))));
        File.WriteAllBytes(Path.Combine(work, "short.bin"), data.Take(40).ToArray());
        File.WriteAllText(Path.Combine(work, "short.gltf"), Scene(oneNode, "{\"uri\":\"short.bin\",\"byteLength\":78}"));
        Check("glTF: a data file that is cut short is reported", Throws<InvalidDataException>(() => ScanReader.Read(Path.Combine(work, "short.gltf"))));
        File.WriteAllText(Path.Combine(work, "missing.gltf"), Scene(oneNode, "{\"uri\":\"nowhere.bin\",\"byteLength\":78}"));
        Check("glTF: a missing data file is reported by name", Throws<FileNotFoundException>(() => ScanReader.Read(Path.Combine(work, "missing.gltf"))));
        File.WriteAllText(Path.Combine(work, "notgltf.gltf"), "this is not a glTF file");
        File.WriteAllBytes(Path.Combine(work, "notglb.glb"), new byte[64]);
        Check("glTF: a file that is not glTF is refused", Throws<InvalidDataException>(() => ScanReader.Read(Path.Combine(work, "notgltf.gltf")))
            && Throws<InvalidDataException>(() => ScanReader.Read(Path.Combine(work, "notglb.glb"))));

        // ---- The zip Sketchfab's download service gives: scene.gltf, scene.bin and a textures folder.
        string zipped = Path.Combine(work, "human-femur-sketchfab-gltf.zip");
        WriteZip(zipped, ("scene.gltf", System.Text.Encoding.UTF8.GetBytes(Scene(oneNode, "{\"uri\":\"scene.bin\",\"byteLength\":78}"))), ("scene.bin", data), ("license.txt", new byte[] { 65 }));
        ExtractResult unpacked = ArchiveExtractor.Extract(zipped);
        Check("glTF: in an unpacked download the scene file is offered as the scan, and its data file is not",
            unpacked.ScanFiles.Count == 1 && Path.GetFileName(unpacked.ScanFiles[0]) == "scene.gltf" && ScanReader.Read(unpacked.ScanFiles[0]).TriangleCount == 1);
    }

    private static void Library(ContentPack pack, string temp)
    {
        string packCopy = CopyPack(pack, temp, "library-pack");
        string packRecordsBefore = File.ReadAllText(Path.Combine(packCopy, "specimens.json"));
        string store = Path.Combine(temp, "library-store");
        string scans = Path.Combine(temp, "library-scans");
        string square = File.ReadAllText(Path.Combine(temp, "square.obj"));
        void Put(string relative)
        {
            string path = Path.Combine(scans, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, square);
        }
        Put("Femur_L.obj");
        Put("patella.obj");
        Put("mystery scan.obj");
        Put(Path.Combine("spine", "atlas c1", "model.obj"));
        Put(Path.Combine("spine", "plastic axis", "model.obj"));
        Put(Path.Combine("arm", "RightHumerus.obj"));
        File.WriteAllText(Path.Combine(scans, "notes.txt"), "not a scan");
        File.WriteAllText(Path.Combine(scans, "picture.png"), "not a scan");

        // ---- Finding the files.
        ModelFolder top = new() { Path = scans, IncludeSubfolders = false };
        ModelFolder deep = new() { Path = scans, IncludeSubfolders = true, LeaveOut = "plastic, nothing-like-this" };
        Check("folders: without subfolders, only the scan files in the folder itself are found",
            ModelLibrary.FindScans(top).Select(Path.GetFileName).SequenceEqual(new[] { "Femur_L.obj", "mystery scan.obj", "patella.obj" }));
        List<string> all = ModelLibrary.FindScans(deep);
        Check("folders: with subfolders, scan files at every depth are found; other files are not, nor are files a leave-out word matches",
            all.Count == 5 && all.All(f => f.EndsWith(".obj")) && all.All(f => !f.Contains("plastic")) && all.Any(f => f.Contains("atlas c1")));

        // ---- Which bone, from the names.
        string Guessed(string relative) => ModelLibrary.Guess(pack, Path.Combine(scans, relative), scans).BoneId;
        Check("folders: a bone and its side are read from the file's own name, a lone L or R standing for left or right",
            Guessed("Femur_L.obj") == "femur_l" && Guessed(Path.Combine("arm", "RightHumerus.obj")) == "humerus_r");
        Check("folders: a file with a plain name takes its bone from the folders it is in", Guessed(Path.Combine("spine", "atlas c1", "model.obj")) == "c1_atlas");
        BoneGuess sideless = ModelLibrary.Guess(pack, Path.Combine(scans, "patella.obj"), scans);
        Check("folders: a paired bone with no side in its name is not guessed at, but the bone is offered", sideless.BoneId == "" && sideless.Search.Length > 0 && sideless.Note.Contains("left or right"));
        Check("folders: a name with no bone in it is left unknown", Guessed("mystery scan.obj") == "" && ModelLibrary.Guess(pack, Path.Combine(scans, "mystery scan.obj"), scans).Note.Contains("No bone"));

        // ---- Reading them: each becomes one of the person's own scans; the pack is not touched.
        LibraryState state = new();
        Check("folders: a folder is added once, and one that does not exist is not added",
            ModelLibrary.AddFolder(state, deep) && ModelLibrary.AddFolder(state, new ModelFolder { Path = scans + Path.DirectorySeparatorChar, LeaveOut = "plastic" }) && state.Folders.Count == 1
            && !ModelLibrary.AddFolder(state, new ModelFolder { Path = Path.Combine(temp, "no-such-folder") }));
        ModelFolder folder = state.Folders[0];
        FakeServices services = new();
        List<string> waiting = ModelLibrary.Waiting(state, folder);
        foreach (string file in waiting) ModelLibrary.Read(pack, packCopy, store, state, folder, file, services);
        List<Specimen> own = SpecimenStore.Read(store);
        Check("folders: every file found is read and becomes a scan in the person's own store",
            waiting.Count == 5 && own.Count == 5 && state.Files.Count(f => f.State == "read" && !f.InPack) == 5 && own.All(s => File.Exists(Path.Combine(store, s.Meshes.Display))));
        Check("folders: scans whose names settle the bone are filed under it; the others under 'unknown'",
            own.Count(s => s.Bone == "femur_l") == 1 && own.Count(s => s.Bone == "humerus_r") == 1 && own.Count(s => s.Bone == "c1_atlas") == 1
            && own.Count(s => s.Bone == ContentPack.UnknownBoneId) == 2);
        Check("folders: a person's own scans need no licence, and their records say where the file is and that they are not part of the pack",
            own.All(s => s.Provenance.Licence.StartsWith("For your own use") && s.Provenance.Source.StartsWith("Your own scan: ") && s.Provenance.Notes.Contains("Read from a model folder on this computer.")
                && s.Provenance.Notes.Contains(scans)));
        Check("folders: the pack's own list of scans is not touched", File.ReadAllText(Path.Combine(packCopy, "specimens.json")) == packRecordsBefore);
        ModelLibrary.Save(store, state);
        LibraryState reloaded = ModelLibrary.Load(store, out string libraryProblem);
        Check("folders: the folders and what was read from them are remembered", libraryProblem.Length == 0 && reloaded.Folders.Count == 1 && reloaded.Folders[0].LeaveOut == "plastic" && reloaded.Files.Count == 5);
        Check("folders: read again, nothing is waiting", ModelLibrary.Waiting(reloaded, reloaded.Folders[0]).Count == 0);

        // ---- The app's view: the pack with the person's scans beside its own.
        ContentPack merged = pack.WithOwnScans(store, own);
        Specimen unknown = merged.SpecimensOf(ContentPack.UnknownBoneId)[0];
        Check("folders: the app lists a person's own scans beside the pack's, knows which are theirs, and where each one's files are",
            merged.Specimens.Count == pack.Specimens.Count + 5 && merged.OwnScans.Count() == 5 && merged.IsOwn(unknown) && merged.DirectoryOf(unknown) == store
            && merged.Specimens.Where(s => !merged.IsOwn(s)).All(s => merged.DirectoryOf(s) == pack.Directory) && merged.Bones.Count == pack.Bones.Count);
        Check("folders: an unmatched scan has a stand-in bone, so it can be shown and named", merged.BoneById(unknown.Bone) == ContentPack.UnknownBone && merged.BoneDisplayName(ContentPack.UnknownBone) == "Unknown bone");
        Check("folders: the count of bones the pack itself has scanned leaves a person's own scans out", merged.BonesScannedInPack() == pack.BonesWithReferenceScan());

        // ---- Where an unknown scan belongs, and the groups the app makes by itself.
        Specimen sidelessScan = merged.Specimens.First(s => merged.IsOwn(s) && s.Provenance.Source.Contains("patella"));
        Specimen mysteryScan = merged.Specimens.First(s => merged.IsOwn(s) && s.Provenance.Source.Contains("mystery"));
        BoneGuess kneecapGuess = ModelLibrary.GuessFor(merged, state, sidelessScan);
        Check("verify: a scan known to be one of two bones names both, and belongs to the smallest group that holds them",
            kneecapGuess.Candidates.OrderBy(c => c).SequenceEqual(new[] { "patella_l", "patella_r" }) && kneecapGuess.BoneName.Length > 0
            && merged.NearestGroup(kneecapGuess.Candidates).Length > 0 && merged.BonesInGroup(merged.NearestGroup(kneecapGuess.Candidates)).Any(b => b.Id == "patella_l"));
        Check("verify: a scan with no bone in its name has no candidates, and one whose bone is settled has none either",
            ModelLibrary.GuessFor(merged, state, mysteryScan).Candidates.Count == 0
            && ModelLibrary.GuessFor(merged, state, merged.Specimens.First(s => s.Bone == "femur_l" && merged.IsOwn(s))).Candidates.Count == 0);
        BoneGuess neck = ModelLibrary.Guess(pack, Path.Combine(scans, "cervical vertebra.obj"), scans);
        Check("verify: a file named only 'cervical vertebra' is one of the cervical vertebrae, and belongs with them",
            neck.BoneId == "" && neck.Candidates.Count > 1 && neck.Candidates.All(c => pack.BonesInGroup("cervical").Any(b => b.Id == c)) && pack.NearestGroup(neck.Candidates) == "cervical");
        Console.WriteLine($"      'cervical vertebra' may be: {string.Join(", ", neck.Candidates)}; nearest group: {pack.NearestGroup(neck.Candidates)}");
        BoneGuess Named(string name) => ModelLibrary.Guess(pack, Path.Combine(scans, name + ".obj"), scans);
        Check("verify: a rib of no number is one of the ribs, and a left rib one of the left ribs; neither is taken for one particular rib",
            Named("rib").BoneId == "" && Named("rib").Candidates.Count == 24 && pack.NearestGroup(Named("rib").Candidates) == "ribs"
            && Named("left rib").Candidates.Count == 12 && Named("left rib").Candidates.All(c => c.EndsWith("_l")) && Named("Rib 2 left").BoneId == "rib_2_l");
        Check("verify: other kinds of bone are known by their kind too: a thoracic vertebra, a metacarpal, a molar, a phalanx",
            pack.NearestGroup(Named("thoracic vertebra").Candidates) == "thoracic" && pack.NearestGroup(Named("Metacarpal_R").Candidates) == "metacarpals"
            && Named("Metacarpal_R").Candidates.All(c => c.EndsWith("_r")) && pack.NearestGroup(Named("molar").Candidates) == "molars"
            && Named("phalanx").Candidates.Count > 20 && Named("phalanx").Note.Contains("which one") && Named("cervical vertebra").Search == "cervical"
            && Named("cervical vertebra").Note.Contains("one of the cervical vertebrae"));
        Check("verify: a whole region is not a kind of bone, and a named bone is still itself",
            Named("skull").Candidates.Count == 0 && Named("hand").Candidates.Count == 0 && Named("atlas").BoneId == "c1_atlas" && Named("T5").BoneId == "t5" && Named("lumbar vertebra L3").BoneId == "l3");
        Check("verify: when the list no longer knows the file, the name in the scan's own record is used",
            ModelLibrary.GuessFor(merged, new LibraryState(), sidelessScan).Candidates.Count == 2);
        Check("sources: a person's scan is from the folder it sits in below its model folder, or from the model folder itself",
            ModelLibrary.SourceFolderOf(state, merged.Specimens.First(s => s.Bone == "c1_atlas" && merged.IsOwn(s)).Id) == "spine"
            && ModelLibrary.SourceFolderOf(state, merged.Specimens.First(s => s.Bone == "humerus_r" && merged.IsOwn(s)).Id) == "arm"
            && ModelLibrary.SourceFolderOf(state, sidelessScan.Id) == "library-scans" && ModelLibrary.SourceFolderOf(state, "no_such_scan") == "");
        Check("sources: a short name is taken from the source a record states",
            ScanGroups.SourceName("Andreas Kontny, 3D-scan collection of human bones, Department of Anatomy (via Sketchfab)") == "Andreas Kontny"
            && ScanGroups.SourceName("UNCG Imaging Lab (creator: Cory Henderson), anthropology department collections") == "UNCG Imaging Lab"
            && ScanGroups.SourceName("UNCG Imaging Lab") == "UNCG Imaging Lab" && ScanGroups.SourceName("Edgars Edelmers, \"Zygomatic bone (micro-CT)\" (via Sketchfab)") == "Edgars Edelmers"
            && ScanGroups.SourceName("Your own scan: femur.obj") == "" && ScanGroups.SourceName("") == "");
        {
            ScanMarks marks = new();
            string SourceOf(Specimen scan) => merged.IsOwn(scan) ? ModelLibrary.SourceFolderOf(state, scan.Id) : ScanGroups.SourceName(scan.Provenance.Source);
            bool ToVerify(Specimen scan) => ModelLibrary.GuessFor(merged, state, scan).Candidates.Count > 0;
            marks.EnsureSources(merged.Specimens.Select(SourceOf));
            List<ScanGroup> groups = ScanGroups.Of(merged, marks, SourceOf, ToVerify, showIgnored: false);
            ScanGroup? Group(string id) => groups.FirstOrDefault(g => g.Id == id);
            Check("groups: scans of unknown bone are grouped, and those known to be one of a few bones are grouped apart, to verify",
                Group(ScanGroups.UnknownId)?.Scans.SequenceEqual(new[] { mysteryScan.Id }) == true && Group(ScanGroups.VerifyId)?.Scans.SequenceEqual(new[] { sidelessScan.Id }) == true);
            Check("groups: there is a group for each source, in its colour, holding every scan from it",
                Group(ScanGroups.SourcePrefix + "spine")?.Scans.Count == 1 && Group(ScanGroups.SourcePrefix + "library-scans")?.Scans.Count == 3
                && Group(ScanGroups.SourcePrefix + "spine")!.Colour == marks.SourceColour("spine") && Group(ScanGroups.SourcePrefix + "spine")!.Name == "From spine"
                && groups.Where(g => g.Id.StartsWith(ScanGroups.SourcePrefix)).Sum(g => g.Scans.Count) == merged.Specimens.Count
                && groups.Count(g => g.Id.StartsWith(ScanGroups.SourcePrefix)) == merged.Specimens.Select(SourceOf).Distinct().Count());
            Check("groups: with nothing rated, coded or ignored there are no groups for those", groups.All(g => !g.Id.StartsWith(ScanGroups.StarsPrefix) && !g.Id.StartsWith(ScanGroups.CodePrefix) && g.Id != ScanGroups.IgnoredId));
            ColourCode fracture = marks.Add("Fracture", "#ff0000");
            marks.Rate(sidelessScan.Id, 5);
            marks.Rate(mysteryScan.Id, 5);
            marks.Rate(merged.Specimens[0].Id, 2);
            marks.Assign(mysteryScan.Id, fracture.Id, true);
            groups = ScanGroups.Of(merged, marks, SourceOf, ToVerify, showIgnored: false);
            List<string> rated = groups.Where(g => g.Id.StartsWith(ScanGroups.StarsPrefix)).Select(g => g.Id).ToList();
            Check("groups: there is a group for each rating in use, best first, and for each colour code in use, in its colour",
                rated.SequenceEqual(new[] { ScanGroups.StarsPrefix + "5", ScanGroups.StarsPrefix + "2" }) && Group(ScanGroups.StarsPrefix + "5")!.Scans.Count == 2
                && Group(ScanGroups.StarsPrefix + "5")!.Name == "5 stars" && Group(ScanGroups.CodePrefix + fracture.Id)?.Scans.SequenceEqual(new[] { mysteryScan.Id }) == true
                && Group(ScanGroups.CodePrefix + fracture.Id)!.Colour == "#ff0000" && Group(ScanGroups.CodePrefix + fracture.Id)!.Name == "Fracture");
            marks.Ignore(mysteryScan.Id, true);
            groups = ScanGroups.Of(merged, marks, SourceOf, ToVerify, showIgnored: false);
            Check("groups: a scan set aside is in no group while ignored scans are hidden",
                groups.All(g => !g.Scans.Contains(mysteryScan.Id)) && Group(ScanGroups.UnknownId) == null && Group(ScanGroups.CodePrefix + fracture.Id) == null);
            groups = ScanGroups.Of(merged, marks, SourceOf, ToVerify, showIgnored: true);
            Check("groups: with ignored scans on show, they are in a group of their own and in no other",
                Group(ScanGroups.IgnoredId)?.Scans.SequenceEqual(new[] { mysteryScan.Id }) == true && groups.Count(g => g.Scans.Contains(mysteryScan.Id)) == 1);
        }

        // ---- Assigning an unknown scan to a bone.
        string kneecap = own.First(s => s.Bone == ContentPack.UnknownBoneId && s.Provenance.Source.Contains("patella")).Id;
        Check("folders: an unknown scan can be assigned to a bone, and only to a real one",
            !ModelLibrary.Assign(pack, store, kneecap, "no_such_bone") && !ModelLibrary.Assign(pack, store, kneecap, ContentPack.UnknownBoneId)
            && ModelLibrary.Assign(pack, store, kneecap, "patella_l") && SpecimenStore.Read(store).First(s => s.Id == kneecap).Bone == "patella_l");

        // ---- Removing one keeps it out; a changed file is read again.
        string femur = own.First(s => s.Bone == "femur_l").Id;
        SpecimenStore.Remove(store, femur);
        Check("folders: a scan the person removes is not read in again", ModelLibrary.MarkRemoved(state, femur) && ModelLibrary.Waiting(state, folder).Count == 0);
        Check("folders: unless they ask for the folder's removed files to be tried again", ModelLibrary.TryAgain(state, folder) == 1 && ModelLibrary.Waiting(state, folder).Single().EndsWith("Femur_L.obj"));
        Put("new-arrival sternum.obj");
        File.SetLastWriteTimeUtc(Path.Combine(scans, "patella.obj"), DateTime.UtcNow.AddMinutes(5));
        Check("folders: a new file and a file changed since it was read are both waiting", ModelLibrary.Waiting(state, folder).Count == 3);
        File.WriteAllText(Path.Combine(scans, "broken ulna left.obj"), "v 0 0 0\n");
        LibraryFile broken = ModelLibrary.Read(pack, packCopy, store, state, folder, Path.Combine(scans, "broken ulna left.obj"), services);
        Check("folders: a file that cannot be read is reported, kept out, and not tried again until asked",
            broken.State == "failed" && broken.Note.Contains("could not be read") && SpecimenStore.Read(store).All(s => !s.Provenance.Source.Contains("broken"))
            && !ModelLibrary.Waiting(state, folder).Any(f => f.Contains("broken")));

        // ---- Deleting the original file for good: only a file read from a model folder, and only that file.
        string mysteryFile = Path.Combine(scans, "mystery scan.obj");
        string mysteryId = own.First(s => s.Provenance.Source.Contains("mystery")).Id;
        Check("delete: the file a scan was read from is known while it is there", ModelLibrary.OriginalOf(state, mysteryId) == mysteryFile && ModelLibrary.OriginalOf(state, "no_such_scan") == "");
        LibraryState elsewhere = new() { Files = { new LibraryFile { File = mysteryFile, Scan = mysteryId, State = "read" } } };
        Check("delete: a file that is not in one of the person's model folders is never deleted",
            ModelLibrary.DeleteOriginal(elsewhere, mysteryId, out string notInFolder) == "" && notInFolder.Contains("left alone") && File.Exists(mysteryFile)
            && ModelLibrary.DeleteOriginal(state, "no_such_scan", out string notKnown) == "" && notKnown.Length > 0);
        int filesBefore = Directory.GetFiles(scans, "*", SearchOption.AllDirectories).Length;
        Check("delete: asked to, the original file is deleted for good, that file only, and the list forgets it",
            ModelLibrary.DeleteOriginal(state, mysteryId, out string deleteProblem) == mysteryFile && deleteProblem.Length == 0 && !File.Exists(mysteryFile)
            && Directory.GetFiles(scans, "*", SearchOption.AllDirectories).Length == filesBefore - 1 && state.Files.All(f => f.Scan != mysteryId)
            && ModelLibrary.OriginalOf(state, mysteryId) == "" && !ModelLibrary.Waiting(state, folder).Any(f => f.Contains("mystery")));

        // ---- Models still in the archives they were downloaded as: unpacked beside the archive, then read like any other file.
        {
            string zips = Path.Combine(temp, "library-zips"), zipStore = Path.Combine(temp, "library-zips-store");
            Directory.CreateDirectory(Path.Combine(zips, "inside"));
            byte[] squareBytes = System.Text.Encoding.UTF8.GetBytes(square);
            // As a download often comes: the model in an archive inside the archive, with pictures beside it.
            string innerZip = Path.Combine(temp, "inner-model.zip");
            WriteZip(innerZip, ("Tibia_L.obj", squareBytes));
            string tibiaZip = Path.Combine(zips, "left-tibia-scan.zip");
            WriteZip(tibiaZip, ("source/model.zip", File.ReadAllBytes(innerZip)), ("textures/skin.png", new byte[] { 1 }));
            // One model in two formats.
            WriteZip(Path.Combine(zips, "patella right.zip"), ("patella right.obj", squareBytes), ("patella right.stl", new byte[] { 0 }), ("readme.txt", new byte[] { 65 }));
            WriteZip(Path.Combine(zips, "inside", "RightHumerus.zip"), ("RightHumerus.obj", squareBytes));
            WriteZip(Path.Combine(zips, "plastic femur.zip"), ("femur.obj", squareBytes));
            WriteZip(Path.Combine(zips, "drawings.zip"), ("drawing.fbx", new byte[] { 1 }));
            string brokenZip = Path.Combine(zips, "broken.zip");
            File.WriteAllText(brokenZip, "this is not an archive");

            ModelFolder shallow = new() { Path = zips, IncludeSubfolders = false, LeaveOut = "plastic" };
            ModelFolder deepZips = new() { Path = zips, IncludeSubfolders = true, LeaveOut = "plastic" };
            Check("archives: the .zip files of a folder are found, with those in the folders inside it when asked, and not those a leave-out word matches",
                ModelLibrary.FindArchives(shallow).Select(Path.GetFileName).SequenceEqual(new[] { "broken.zip", "drawings.zip", "left-tibia-scan.zip", "patella right.zip" })
                && ModelLibrary.FindArchives(deepZips).Count == 5 && ModelLibrary.FindArchives(deepZips).Any(f => f.EndsWith("RightHumerus.zip")));
            Check("archives: before they are unpacked there is no scan file to read", ModelLibrary.FindScans(shallow).Count == 0 && ModelLibrary.FindScans(deepZips).Count == 0);

            LibraryState zipState = new();
            ModelLibrary.AddFolder(zipState, shallow);
            (int unpackedNow, int failedNow) = ModelLibrary.UnpackArchives(zipState, shallow);
            string tibiaObj = Path.Combine(zips, "left-tibia-scan", "source", "model", "Tibia_L.obj");
            Check($"archives: each is unpacked into a folder beside it with its name, an archive inside it too, and the archive itself is left as it was ({unpackedNow} unpacked, {failedNow} failed)",
                unpackedNow == 2 && failedNow == 2 && File.Exists(tibiaObj) && File.Exists(tibiaZip) && ModelLibrary.UnpackedFolderOf(tibiaZip) == Path.Combine(zips, "left-tibia-scan")
                && File.Exists(Path.Combine(zips, "patella right", "patella right.obj")) && !Directory.Exists(Path.Combine(zips, "plastic femur")) && !Directory.Exists(Path.Combine(zips, "inside", "RightHumerus"))
                && !Directory.Exists(Path.Combine(zips, "drawings")) && Directory.GetDirectories(zips, "*" + ModelLibrary.UnpackingSuffix).Length == 0);
            LibraryFile? badZip = zipState.Files.FirstOrDefault(f => f.File == brokenZip), noScans = zipState.Files.FirstOrDefault(f => f.File.EndsWith("drawings.zip"));
            Check($"archives: one that cannot be unpacked, and one with no scan file in it, are reported with the reason and do not stop the rest ({badZip?.Note} | {noScans?.Note})",
                zipState.Files.Count == 2 && badZip is { State: "failed" } && badZip.Note.Contains("could not be unpacked") && noScans is { State: "failed" } && noScans.Note.Contains("no scan file") && noScans.Note.Contains(".fbx"));
            List<string> zipScans = ModelLibrary.FindScans(shallow);
            Check("archives: the scan files unpacked from a folder's archives are the folder's, even when the folders inside it are not asked for; of one model in two formats, one is listed",
                zipScans.Count == 2 && zipScans.Contains(tibiaObj) && zipScans.Any(f => f.EndsWith("patella right.obj")) && !zipScans.Any(f => f.EndsWith(".stl")));
            Check("archives: an archive inside an unpacked archive is known too, and being unpacked already it is left as it is",
                ModelLibrary.FindArchives(shallow).Count == 5 && ModelLibrary.FindArchives(shallow).Any(f => f.EndsWith(Path.Combine("left-tibia-scan", "source", "model.zip"))));
            FakeServices zipServices = new();
            foreach (string file in ModelLibrary.Waiting(zipState, shallow)) ModelLibrary.Read(pack, packCopy, zipStore, zipState, shallow, file, zipServices);
            List<Specimen> fromZips = SpecimenStore.Read(zipStore);
            Check($"archives: the scans inside are read and filed under their bones ({string.Join(", ", fromZips.Select(z => z.Bone))})",
                fromZips.Count == 2 && fromZips.Any(z => z.Bone == "tibia_l") && fromZips.Any(z => z.Bone == "patella_r") && zipState.Files.Count(f => f.State == "read") == 2);
            DateTime unpackedAt = File.GetLastWriteTimeUtc(tibiaObj);
            (int unpackedAgain, int failedAgain) = ModelLibrary.UnpackArchives(zipState, shallow);
            Check("archives: looked at again, nothing is unpacked twice, nothing is waiting, and a failed archive is not tried again until asked",
                unpackedAgain == 3 && failedAgain == 0 && File.GetLastWriteTimeUtc(tibiaObj) == unpackedAt && ModelLibrary.Waiting(zipState, shallow).Count == 0 && zipState.Files.Count == 4);
            File.Delete(brokenZip);
            WriteZip(brokenZip, ("Fibula_L.obj", squareBytes));
            File.SetLastWriteTimeUtc(brokenZip, DateTime.UtcNow.AddMinutes(7));
            (int unpackedThird, int failedThird) = ModelLibrary.UnpackArchives(zipState, shallow);
            Check("archives: a failed archive that has been replaced is unpacked, and its scan is then waiting to be read",
                unpackedThird == 4 && failedThird == 0 && zipState.Files.All(f => f.File != brokenZip) && ModelLibrary.Waiting(zipState, shallow).Single().EndsWith("Fibula_L.obj"));
            Check("archives: 'try again' forgets a failed archive too", ModelLibrary.TryAgain(zipState, shallow) == 1 && ModelLibrary.UnpackArchives(zipState, shallow) == (4, 1));
            ModelLibrary.UnpackArchives(zipState, deepZips);
            Check("archives: with the folders inside it asked for, their archives are unpacked and read too",
                File.Exists(Path.Combine(zips, "inside", "RightHumerus", "RightHumerus.obj")) && ModelLibrary.Waiting(zipState, deepZips).Any(f => f.EndsWith("RightHumerus.obj"))
                && !ModelLibrary.FindScans(deepZips).Any(f => f.EndsWith(".stl")) && ModelLibrary.FindScans(deepZips).Count == 4);

            // ---- What is already unpacked is never touched: it may have been worked on, or saved again with its features.
            string patellaObj = Path.Combine(zips, "patella right", "patella right.obj"), patellaNote = Path.Combine(zips, "patella right", "readme.txt");
            File.AppendAllText(patellaObj, "# changed since it was unpacked\n");
            File.WriteAllText(Path.Combine(zips, "patella right", "patella right with features.glb.txt"), "saved beside the model");
            File.Delete(patellaNote);
            DateTime changedAt = File.GetLastWriteTimeUtc(patellaObj);
            (int unpackedAfterChange, int failedAfterChange) = ModelLibrary.UnpackArchives(zipState, deepZips);
            Check($"archives: a model changed after it was unpacked is not written over, a file added beside it stays, and a file deleted from it is not brought back ({unpackedAfterChange} looked at, {failedAfterChange} failed)",
                failedAfterChange == 0 && File.ReadAllText(patellaObj).EndsWith("# changed since it was unpacked\n") && File.GetLastWriteTimeUtc(patellaObj) == changedAt
                && File.Exists(Path.Combine(zips, "patella right", "patella right with features.glb.txt")) && !File.Exists(patellaNote));
            // A download unpacked by hand, with files of the person's own in it and the model still in an archive inside.
            string byHand = Path.Combine(zips, "ulna by hand");
            Directory.CreateDirectory(Path.Combine(byHand, "source"));
            WriteZip(Path.Combine(zips, "ulna by hand.zip"), ("source/model.zip", File.ReadAllBytes(innerZip)), ("notes.txt", new byte[] { 65, 66, 67 }));
            File.WriteAllText(Path.Combine(byHand, "notes.txt"), "my own notes, longer than the archive's");
            WriteZip(Path.Combine(byHand, "source", "Ulna_L.zip"), ("Ulna_L.obj", squareBytes));
            ModelLibrary.UnpackArchives(zipState, shallow);
            Check("archives: a folder unpacked by hand is left exactly as it is, and a model still in an archive inside it is unpacked beside that archive and found",
                File.ReadAllText(Path.Combine(byHand, "notes.txt")) == "my own notes, longer than the archive's" && !File.Exists(Path.Combine(byHand, "source", "model.zip"))
                && File.Exists(Path.Combine(byHand, "source", "Ulna_L", "Ulna_L.obj")) && ModelLibrary.FindScans(shallow).Any(f => f.EndsWith(Path.Combine("Ulna_L", "Ulna_L.obj"))));
            // A folder left half-unpacked when the app was closed is the app's own: cleared, never read, and the archive unpacked whole.
            WriteZip(Path.Combine(zips, "radius left.zip"), ("Radius_L.obj", squareBytes));
            string halfDone = Path.Combine(zips, "radius left" + ModelLibrary.UnpackingSuffix);
            Directory.CreateDirectory(halfDone);
            File.WriteAllText(Path.Combine(halfDone, "half.obj"), "v 0 0 0\n");
            bool halfNotRead = !ModelLibrary.FindScans(deepZips).Any(f => f.Contains(ModelLibrary.UnpackingSuffix));
            ModelLibrary.UnpackArchives(zipState, shallow);
            Check("archives: a folder left half-unpacked is never read from, and is cleared when its archive is unpacked whole",
                halfNotRead && !Directory.Exists(halfDone) && File.Exists(Path.Combine(zips, "radius left", "Radius_L.obj")) && !File.Exists(Path.Combine(zips, "radius left", "half.obj")));
            // The unpacker itself, as the import wizard uses it: a file already there is kept, whatever its size.
            string keepZip = Path.Combine(temp, "keep-what-is-there.zip");
            WriteZip(keepZip, ("model.obj", squareBytes), ("about.txt", new byte[] { 1, 2, 3 }));
            ArchiveExtractor.Extract(keepZip);
            string aboutFile = Path.Combine(temp, "keep-what-is-there", "about.txt");
            File.WriteAllText(aboutFile, "changed by the person");
            ExtractResult keptResult = ArchiveExtractor.Extract(keepZip);
            Check($"archive: unpacked again over a file that was changed, the changed file is kept and said to be ({keptResult.FilesKept} kept, {keptResult.FilesAlreadyThere} already there, {keptResult.FilesWritten} written)",
                keptResult.FilesKept == 1 && keptResult.FilesAlreadyThere == 1 && keptResult.FilesWritten == 0 && File.ReadAllText(aboutFile) == "changed by the person");
        }

        // ---- One credit line in an author's folder credits one model, not every model in the folder.
        {
            string author = Path.Combine(temp, "credits-one-line", "Some Lab");
            string hipFile = Path.Combine(author, "right-os-coxa", "source", "Right Os Coxa", "Right Os Coxa.obj");
            string ribFile = Path.Combine(author, "second-left-rib", "source", "Left Rib 2", "Left Rib 2.obj");
            foreach (string file in new[] { hipFile, ribFile })
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, square);
            }
            File.WriteAllText(Path.Combine(author, "credits.txt"),
                "\"Right Os Coxa\" (https://skfb.ly/example) by Some Lab is licensed under Creative Commons Attribution (http://creativecommons.org/licenses/by/4.0/).");
            Check("credits: the only line in an author's folder is used for the model it names", CreditLine.FindFor(hipFile).Contains("Right Os Coxa"));
            Check("credits: and not for another model in the same author's folder, which then has no credit line and stays out of the pack",
                CreditLine.FindFor(ribFile) == "" && ModelLibrary.WhyNotPack(new ModelFolder { Path = author, ForPack = true, RealBone = true }, ribFile, "rib_2_l").Contains("no credit line"));
            string alone = Path.Combine(temp, "credits-one-model", "Another Lab");
            string onlyFile = Path.Combine(alone, "some-download", "source", "model.obj");
            Directory.CreateDirectory(Path.GetDirectoryName(onlyFile)!);
            File.WriteAllText(onlyFile, square);
            File.WriteAllText(Path.Combine(alone, "credits.txt"),
                "\"Human vomer\" (https://example.org/models/vomer) by Another Lab is licensed under Creative Commons Attribution (http://creativecommons.org/licenses/by/4.0/).");
            string beside = Path.Combine(temp, "credits-beside", "scan.obj");
            Directory.CreateDirectory(Path.GetDirectoryName(beside)!);
            File.WriteAllText(beside, square);
            File.WriteAllText(Path.Combine(temp, "credits-beside", "credits.txt"),
                "\"Human vomer\" (https://example.org/models/vomer) by Another Lab is licensed under Creative Commons Attribution (http://creativecommons.org/licenses/by/4.0/).");
            Check("credits: a single line is still used when the credits file can only be about one model: one folder under it, or the file beside the scan",
                CreditLine.FindFor(onlyFile).Contains("Human vomer") && CreditLine.FindFor(beside).Contains("Human vomer"));
        }

        // ---- A folder that feeds the pack: only scans that are cleared go in.
        string forPack = Path.Combine(temp, "library-for-pack", "Example_Author");
        Directory.CreateDirectory(Path.Combine(forPack, "human-vomer"));
        Directory.CreateDirectory(Path.Combine(forPack, "left-tibia-nc"));
        Directory.CreateDirectory(Path.Combine(forPack, "odd-bone"));
        File.WriteAllText(Path.Combine(forPack, "human-vomer", "Vomer.obj"), square);
        File.WriteAllText(Path.Combine(forPack, "left-tibia-nc", "Tibia.obj"), square);
        File.WriteAllText(Path.Combine(forPack, "odd-bone", "Thing.obj"), square);
        File.WriteAllText(Path.Combine(forPack, "credits.txt"),
            "\"Human vomer\" (https://example.org/models/vomer) by Example Author is licensed under Creative Commons Attribution (http://creativecommons.org/licenses/by/4.0/).\n"
            + "\"Left tibia NC\" (https://example.org/models/tibia) by Example Author is licensed under CC Attribution-NonCommercial (http://creativecommons.org/licenses/by-nc/4.0/).\n"
            + "\"Odd bone\" (https://example.org/models/odd) by Example Author is licensed under Creative Commons Attribution (http://creativecommons.org/licenses/by/4.0/).\n");
        LibraryState packState = new();
        ModelFolder feeding = new() { Path = forPack, ForPack = true, RealBone = false, Method = "Surface scan" };
        ModelLibrary.AddFolder(packState, feeding);
        string packStore = Path.Combine(temp, "library-store-2");
        LibraryFile undeclared = ModelLibrary.Read(pack, packCopy, packStore, packState, feeding, Path.Combine(forPack, "human-vomer", "Vomer.obj"), services);
        Check("pack folder: nothing goes into the pack until the folder is declared to hold scans of real bone",
            !undeclared.InPack && undeclared.Note.Contains("not been declared") && File.ReadAllText(Path.Combine(packCopy, "specimens.json")) == packRecordsBefore);
        SpecimenStore.Remove(packStore, undeclared.Scan);
        packState.Files.Clear();
        feeding.RealBone = true;
        foreach (string file in ModelLibrary.Waiting(packState, feeding)) ModelLibrary.Read(pack, packCopy, packStore, packState, feeding, file, services);
        Specimen? vomer = SpecimenStore.Read(packCopy).FirstOrDefault(s => s.Bone == "vomer" && s.Provenance.PageUrl == "https://example.org/models/vomer");
        Check("pack folder: a scan with its bone settled and an allowed licence in the credits file goes into the pack, with its credit, licence and how it was cleared on record",
            vomer != null && vomer.Provenance.Licence == "CC BY 4.0" && vomer.Provenance.Source == "Example Author" && vomer.Provenance.Attribution.Contains("Human vomer")
            && vomer.Provenance.Method == "Surface scan" && vomer.Provenance.Notes.Contains("Read from a model folder.") && vomer.Provenance.Notes.Contains("not confirmed scan by scan")
            && vomer.Review.Contains("without being looked at scan by scan") && packState.Files.Count(f => f.InPack) == 1);
        List<Specimen> held = SpecimenStore.Read(packStore);
        Check("pack folder: a non-commercial scan and one whose bone is not settled stay out of the pack, as the person's own, with the reason",
            SpecimenStore.Read(packCopy).Count == pack.Specimens.Count + 1 && held.Count == 2 && held.Any(s => s.Bone == "tibia_l") && held.Any(s => s.Bone == ContentPack.UnknownBoneId)
            && packState.Files.Any(f => f.Note.Contains("non-commercial")) && packState.Files.Any(f => f.Note.Contains("its bone is not settled")));
        string odd = held.First(s => s.Bone == ContentPack.UnknownBoneId).Id;
        LibraryFile promoted = ModelLibrary.Read(pack, packCopy, packStore, packState, feeding, Path.Combine(forPack, "odd-bone", "Thing.obj"), services, boneOverride: "hyoid");
        Check("pack folder: once its bone is assigned, such a scan can go into the pack", promoted.InPack && SpecimenStore.Read(packCopy).Any(s => s.Id == promoted.Scan && s.Bone == "hyoid") && promoted.Scan != odd);

        // ---- What stands between a file and the pack, asked on its own.
        string vomerFile = Path.Combine(forPack, "human-vomer", "Vomer.obj"), tibiaFile = Path.Combine(forPack, "left-tibia-nc", "Tibia.obj");
        Check("pack folder: a file that meets every condition has nothing against it", ModelLibrary.WhyNotPack(feeding, vomerFile, "vomer") == "");
        Check("pack folder: the reasons are given in turn: not a pack folder, bone unsettled, not declared real bone, licence",
            ModelLibrary.WhyNotPack(new ModelFolder { Path = forPack }, vomerFile, "vomer").Contains("feeds the pack")
            && ModelLibrary.WhyNotPack(feeding, vomerFile, ContentPack.UnknownBoneId).Contains("not settled")
            && ModelLibrary.WhyNotPack(new ModelFolder { Path = forPack, ForPack = true }, vomerFile, "vomer").Contains("real bone")
            && ModelLibrary.WhyNotPack(feeding, tibiaFile, "tibia_l").Contains("non-commercial"));
        Check("folders: the folder a file came from is found, and a file from elsewhere has none",
            ModelLibrary.FolderOf(packState, vomerFile) == packState.Folders[0] && ModelLibrary.FolderOf(packState, Path.Combine(temp, "square.obj")) == null);
        LibraryState copied = ModelLibrary.Copy(packState);
        copied.Files[0].Note = "changed in the copy";
        copied.Folders[0].LeaveOut = "changed";
        Check("folders: a copy of the list can be worked on without touching the original",
            copied.Files.Count == packState.Files.Count && packState.Files[0].Note != "changed in the copy" && packState.Folders[0].LeaveOut != "changed");

        // ---- The sources and licences page.
        ContentPack everything = PackLoader.Load(packCopy).Pack!.WithOwnScans(packStore, SpecimenStore.Read(packStore));
        SourceList sources = SourceList.Of(everything);
        Check("sources: every scan in the pack is listed with its bone, and the person's own scans apart from them",
            sources.Scans.Count == everything.Specimens.Count(sp => !everything.IsOwn(sp) && !sp.Generic) && sources.Generic.Count == everything.Specimens.Count(sp => !everything.IsOwn(sp) && sp.Generic)
            && sources.Own.Count == everything.OwnScans.Count() && sources.Own.Count > 0
            && sources.Scans.All(e => e.Bone.Length > 0 && e.Source.Length > 0));
        SourceEntry? vomerEntry = sources.Scans.FirstOrDefault(e => e.PageUrl == "https://example.org/models/vomer");
        Check("sources: a scan links to its own page and to the text of its licence",
            vomerEntry != null && vomerEntry.LicenceUrl == "https://creativecommons.org/licenses/by/4.0/" && vomerEntry.Credit.Contains("Example Author"));
        Check("sources: the websites the scans came from are offered as places to find more, with a count",
            sources.Places.Any(pl => pl.Name == "example.org" && pl.Address == "https://example.org/" && pl.Scans >= 1 && pl.Authors.Count > 0)
            && sources.Places.Sum(pl => pl.Scans) == sources.Scans.Count(e => e.PageUrl.Length > 0));
        Equal("sources: CC BY 4.0", "https://creativecommons.org/licenses/by/4.0/", SourceList.LicenceAddress("CC BY 4.0"));
        Equal("sources: CC BY-SA 4.0", "https://creativecommons.org/licenses/by-sa/4.0/", SourceList.LicenceAddress("CC BY-SA 4.0"));
        Equal("sources: CC-BY-NC-ND 3.0", "https://creativecommons.org/licenses/by-nc-nd/3.0/", SourceList.LicenceAddress("cc-by-nc-nd 3.0"));
        Equal("sources: CC0", "https://creativecommons.org/publicdomain/zero/1.0/", SourceList.LicenceAddress("CC0 1.0"));
        Equal("sources: a licence whose address is not known gets no link, never a guessed one", "", SourceList.LicenceAddress("Written permission from the museum"));
        Equal("sources: a Creative Commons licence with no version gets no link", "", SourceList.LicenceAddress("CC BY"));

        // ---- The sites under "Finding more scans", managed from within the app (D-091).
        SiteFile packSites = new(), ownSites = new();
        List<SiteRow> siteRows = SiteBook.Rows(sources, packSites, ownSites);
        Check("sites: with no lists kept yet, the sites are those the scans came from, the collection's, each once",
            siteRows.Count == sources.Places.Count && siteRows.All(r => r.Shipped && r.FromScans && !r.Own && !r.Hidden) && siteRows.Select(r => r.Key).Distinct().Count() == siteRows.Count
            && siteRows.Any(r => r.Key == "example.org" && r.Scans >= 1));
        string added = SiteBook.Add(siteRows, new Site { Name = " MorphoSource ", Address = "www.morphosource.org/", About = "CT scans; check each one's licence." }, false, packSites, ownSites);
        siteRows = SiteBook.Rows(sources, packSites, ownSites);
        SiteRow? morpho = siteRows.FirstOrDefault(r => r.Key == "morphosource.org");
        Check("sites: a person adds a site of their own: kept on their list, tidied (https:// given), listed after the collection's as theirs",
            added == "" && ownSites.Sites.Count == 1 && packSites.Sites.Count == 0 && morpho != null && morpho.Own && !morpho.Shipped && morpho.Name == "MorphoSource"
            && morpho.Address == "https://www.morphosource.org/" && siteRows[^1] == morpho);
        Check("sites: the same site is not added twice, however its address is written",
            SiteBook.Add(siteRows, new Site { Name = "Again", Address = "https://morphosource.org/Detail/x" }, false, packSites, ownSites).Contains("already on the list")
            && SiteBook.Add(siteRows, new Site { Name = "Example", Address = "http://www.example.org" }, false, packSites, ownSites).Contains("already on the list") && ownSites.Sites.Count == 1);
        Check("sites: a site needs a name and a web address",
            SiteBook.Add(siteRows, new Site { Name = "", Address = "https://a.example.net" }, false, packSites, ownSites).Contains("name")
            && SiteBook.Add(siteRows, new Site { Name = "Files", Address = "ftp://files.example.net" }, false, packSites, ownSites).Contains("web address")
            && SiteBook.Add(siteRows, new Site { Name = "Nothing", Address = "" }, false, packSites, ownSites).Contains("address") && ownSites.Sites.Count == 1);
        SiteRow example = siteRows.First(r => r.Key == "example.org");
        Check("sites: a person cannot change or remove one of the collection's sites, only hide it; their own they can change and remove",
            SiteBook.CannotChange(example, false) != null && SiteBook.CannotRemove(example, false) != null && SiteBook.CannotChange(morpho!, false) == null && SiteBook.CannotRemove(morpho!, false) == null
            && SiteBook.Change(siteRows, "example.org", new Site { Name = "Mine now", Address = "https://example.org/" }, false, packSites, ownSites).Length > 0);
        string changed = SiteBook.Change(siteRows, "morphosource.org", new Site { Name = "MorphoSource (Duke)", Address = "https://www.morphosource.org/", About = "" }, false, packSites, ownSites);
        siteRows = SiteBook.Rows(sources, packSites, ownSites);
        Check("sites: a person changes their own site's name and what to look for there",
            changed == "" && siteRows.Single(r => r.Key == "morphosource.org").Name == "MorphoSource (Duke)" && siteRows.Single(r => r.Key == "morphosource.org").About == "");
        Check("sites: a change cannot move a site onto one already listed",
            SiteBook.Change(siteRows, "morphosource.org", new Site { Name = "X", Address = "https://example.org/" }, false, packSites, ownSites).Contains("already on the list"));
        string hid = SiteBook.Hide(siteRows, "example.org", true, ownSites);
        siteRows = SiteBook.Rows(sources, packSites, ownSites);
        Check("sites: hiding one of the collection's sites keeps it on the person's computer only, and marks it hidden; their own is removed, not hidden",
            hid == "" && ownSites.Hidden.SequenceEqual(new[] { "example.org" }) && siteRows.Single(r => r.Key == "example.org").Hidden && packSites.Sites.Count == 0
            && SiteBook.Hide(siteRows, "morphosource.org", true, ownSites).Length > 0);
        string ownFile = Path.Combine(temp, "sites", SiteFile.OwnFileName);
        ownSites.Save(ownFile);
        SiteFile ownAgain = SiteFile.Load(ownFile, out string ownProblem);
        Check("sites: the person's list is kept in a file and read back, sites and hidden ones",
            ownProblem == "" && ownAgain.Sites.Count == 1 && ownAgain.Sites[0].Name == "MorphoSource (Duke)" && ownAgain.Hidden.SequenceEqual(new[] { "example.org" }));
        Check("sites: shown again, the site is listed as before",
            SiteBook.Hide(siteRows, "example.org", false, ownSites) == "" && ownSites.Hidden.Count == 0 && !SiteBook.Rows(sources, packSites, ownSites).Single(r => r.Key == "example.org").Hidden);
        string removed = SiteBook.Remove(SiteBook.Rows(sources, packSites, ownSites), "morphosource.org", false, packSites, ownSites);
        Check("sites: a person removes their own site", removed == "" && ownSites.Sites.Count == 0 && SiteBook.Rows(sources, packSites, ownSites).All(r => r.Key != "morphosource.org"));

        // Someone building the collection.
        siteRows = SiteBook.Rows(sources, packSites, ownSites);
        string builderAdded = SiteBook.Add(siteRows, new Site { Name = "Digital Morphology", Address = "https://digimorph.org/", About = "CT scans of specimens." }, true, packSites, ownSites);
        string renamed = SiteBook.Change(siteRows, "example.org", new Site { Name = "Example Museum", Address = "https://example.org/collections/", About = "Its bone scans are under Collections." }, true, packSites, ownSites);
        siteRows = SiteBook.Rows(sources, packSites, ownSites);
        SiteRow exampleNow = siteRows.Single(r => r.Key == "example.org");
        Check("sites: someone building the collection adds to the collection's list, and names a site its scans came from, keeping its count",
            builderAdded == "" && renamed == "" && packSites.Sites.Count == 2 && ownSites.Sites.Count == 0 && siteRows.Single(r => r.Key == "digimorph.org") is { Shipped: true, FromScans: false, InPackFile: true }
            && exampleNow.Name == "Example Museum" && exampleNow.Address == "https://example.org/collections/" && exampleNow.FromScans && exampleNow.InPackFile && exampleNow.Scans >= 1);
        Check("sites: a site the collection's scans came from keeps its address on that site, and is not removed while they are there",
            SiteBook.Change(siteRows, "example.org", new Site { Name = "Moved", Address = "https://elsewhere.example.net/" }, true, packSites, ownSites).Contains("must stay")
            && SiteBook.CannotRemove(exampleNow, true) != null);
        Check("sites: someone building the collection removes a site it lists that none of its scans came from",
            SiteBook.Remove(siteRows, "digimorph.org", true, packSites, ownSites) == "" && packSites.Sites.Count == 1);
        ownSites.Sites.Add(new Site { Name = "Mine", Address = "https://digimorph.org/" });
        packSites.Sites.Add(new Site { Name = "Digital Morphology", Address = "https://digimorph.org/" });
        Check("sites: a site of a person's own that the collection now lists is listed once, as the collection's",
            SiteBook.Rows(sources, packSites, ownSites).Count(r => r.Key == "digimorph.org") == 1 && SiteBook.Rows(sources, packSites, ownSites).Single(r => r.Key == "digimorph.org").Shipped);
        string damaged = Path.Combine(temp, "sites", "damaged.json");
        File.WriteAllText(damaged, "{ not json");
        SiteFile none = SiteFile.Load(damaged, out string damagedProblem);
        File.WriteAllText(damaged, "{\"sites\":[{\"name\":\"Good\",\"address\":\"https://good.example.net/\"},{\"name\":\"\",\"address\":\"nowhere\"},{\"name\":\"Twice\",\"address\":\"https://good.example.net/b\"}]}");
        SiteFile partly = SiteFile.Load(damaged, out string partlyProblem);
        Check("sites: a damaged list reads as empty and says so; sites that cannot be used, or are listed twice, are left out and counted",
            damagedProblem.Length > 0 && none.Sites.Count == 0 && partly.Sites.Count == 1 && partly.Sites[0].Name == "Good" && partlyProblem.Contains("2 sites")
            && SiteFile.Load(Path.Combine(temp, "sites", "missing.json"), out string missingProblem).Sites.Count == 0 && missingProblem == "");
    }

    private static void DownloadService(string temp)
    {
        const string uid = "a9c1f1a88b104c3fbfe975fa10b31b31", token = "0123456789abcdef0123456789abcdef";
        string api = $"https://api.sketchfab.com/v3/models/{uid}/download";
        const string glbAddress = "https://files.example.net/signed/model.glb?expires=300", zipAddress = "https://files.example.net/signed/model.zip?expires=300";
        byte[] glb = Enumerable.Range(0, 200_000).Select(i => (byte)(i * 7)).ToArray();

        List<DownloadOffer> offers = SketchfabSource.ParseDownloadOffers(
            "{\"gltf\":{\"url\":\"" + zipAddress + "\",\"size\":45388265,\"expires\":300},\"usdz\":{\"url\":\"https://files.example.net/m.usdz\",\"size\":5,\"expires\":300},"
            + "\"glb\":{\"url\":\"" + glbAddress + "\",\"size\":200000,\"expires\":300},\"source\":{\"url\":\"https://files.example.net/source.zip\",\"size\":9}}");
        Check("download service: the single-file GLB is preferred, then glTF in a zip; other formats are not taken",
            offers.Select(o => o.Format).SequenceEqual(new[] { "glb", "gltf" }) && offers[0].Url == glbAddress && offers[0].Size == 200000 && offers[1].Size == 45388265);
        Check("download service: an address that is not https is not used",
            SketchfabSource.ParseDownloadOffers("{\"glb\":{\"url\":\"http://files.example.net/m.glb\",\"size\":5},\"gltf\":{\"url\":\"file:///c:/x.zip\"}}").Count == 0);
        Check("download service: the files are named after the model and say they are Sketchfab's copies",
            SketchfabSource.ConvertedFileName("human-femur", "glb") == "human-femur-sketchfab.glb" && SketchfabSource.ConvertedFileName("human-femur", "gltf") == "human-femur-sketchfab-gltf.zip");

        FakeWeb web = new();
        web.Pages[api] = (200, "{\"gltf\":{\"url\":\"" + zipAddress + "\",\"size\":10,\"expires\":300},\"glb\":{\"url\":\"" + glbAddress + "\",\"size\":200000,\"expires\":300}}", "");
        web.Files[glbAddress] = (glb, glb.Length);
        DownloadOffer offer = SketchfabSource.RequestDownloadAsync(uid, "  " + token + " ", web).GetAwaiter().GetResult();
        Check("download service: the request is signed in with the API token, sent to Sketchfab's own service only",
            offer.Format == "glb" && web.Asked.SequenceEqual(new[] { api }) && web.SignIn[api] == "Token " + token);

        string folder = Path.Combine(temp, "download-service", "Eric_Bauer");
        List<string> said = new();
        string saved = SketchfabSource.DownloadAsync(offer, folder, "human-femur", said.Add, web).GetAwaiter().GetResult();
        Check("download service: the file is fetched into the author's folder under the model's name, complete",
            saved == Path.Combine(folder, "human-femur-sketchfab.glb") && File.ReadAllBytes(saved).SequenceEqual(glb) && said.Count > 0 && said[^1].StartsWith("Downloading"));
        Check("download service: the token is not sent to the address the file comes from", web.SignIn[glbAddress] == "");
        Check("download service: no part-file is left behind", Directory.GetFiles(folder).Length == 1);
        int askedBefore = web.Asked.Count;
        SketchfabSource.DownloadAsync(offer, folder, "human-femur", null, web).GetAwaiter().GetResult();
        Check("download service: a file already fetched is not fetched again", web.Asked.Count == askedBefore);

        bool Refused(Func<object> action, string saying)
        {
            try { action(); }
            catch (InvalidOperationException e) { return e.Message.Contains(saying); }
            return false;
        }
        web.Files[zipAddress] = (glb.Take(1000).ToArray(), 5000);
        DownloadOffer cut = new() { Format = "gltf", Url = zipAddress, Size = 5000 };
        Check("download service: a download that stops part way is reported and nothing is kept",
            Refused(() => SketchfabSource.DownloadAsync(cut, folder, "human-femur", null, web).GetAwaiter().GetResult(), "part way") && Directory.GetFiles(folder).Length == 1);
        web.Pages[api] = (401, "{\"detail\":\"Invalid token.\"}", "");
        Check("download service: a token Sketchfab does not accept is reported as such",
            Refused(() => SketchfabSource.RequestDownloadAsync(uid, token, web).GetAwaiter().GetResult(), "did not accept the API token"));
        web.Pages[api] = (403, "{}", "");
        Check("download service: a model the account may not download is reported", Refused(() => SketchfabSource.RequestDownloadAsync(uid, token, web).GetAwaiter().GetResult(), "does not let this account"));
        web.Pages[api] = (200, "{\"usdz\":{\"url\":\"https://files.example.net/m.usdz\",\"size\":5}}", "");
        Check("download service: a model offered only in a format that cannot be read is reported", Refused(() => SketchfabSource.RequestDownloadAsync(uid, token, web).GetAwaiter().GetResult(), "no format"));
        int askedBeforeBad = web.Asked.Count;
        Check("download service: something that is not a token is never sent anywhere",
            Refused(() => SketchfabSource.RequestDownloadAsync(uid, "my password\r\nX-Injected: 1", web).GetAwaiter().GetResult(), "does not look like")
            && Refused(() => SketchfabSource.RequestDownloadAsync(uid, "", web).GetAwaiter().GetResult(), "does not look like") && web.Asked.Count == askedBeforeBad);
    }

    private static void PackFile(string temp)
    {
        ScanMesh square = ScanReader.Read(Path.Combine(temp, "square.obj"));
        byte[] image = { 9, 8, 7, 6, 5 };
        string path = Path.Combine(temp, "square.glb");
        GlbWriter.Write(path, square, "square", image, "image/png");
        (System.Text.Json.JsonElement json, byte[] binary, bool wellFormed) = ReadGlb(path);
        Check("pack file: header and parts are well formed", wellFormed);
        System.Text.Json.JsonElement pbr = json.GetProperty("materials")[0].GetProperty("pbrMetallicRoughness");
        Check("pack file: the material is stated as non-metal, white, and rough",
            pbr.GetProperty("metallicFactor").GetDouble() == 0.0 && pbr.GetProperty("roughnessFactor").GetDouble() == 0.75
            && pbr.GetProperty("baseColorFactor").EnumerateArray().All(v => v.GetDouble() == 1.0));
        System.Text.Json.JsonElement attributes = json.GetProperty("meshes")[0].GetProperty("primitives")[0].GetProperty("attributes");
        Check("pack file: points, normals and texture coordinates are present",
            attributes.TryGetProperty("POSITION", out _) && attributes.TryGetProperty("NORMAL", out _) && attributes.TryGetProperty("TEXCOORD_0", out _)
            && !attributes.TryGetProperty("COLOR_0", out _));
        System.Text.Json.JsonElement position = json.GetProperty("accessors")[attributes.GetProperty("POSITION").GetInt32()];
        Check("pack file: the box around the scan is recorded",
            position.GetProperty("count").GetInt32() == 4 && position.GetProperty("max")[0].GetDouble() == 10.0 && position.GetProperty("min")[1].GetDouble() == 0.0);
        Check("pack file: every part of the data starts on a four-byte boundary",
            json.GetProperty("bufferViews").EnumerateArray().All(v => v.GetProperty("byteOffset").GetInt32() % 4 == 0));

        // The texture coordinate of the top-right corner (1, 1 counted from the bottom) becomes (1, 0) counted from the top.
        System.Text.Json.JsonElement uvView = json.GetProperty("bufferViews")[json.GetProperty("accessors")[attributes.GetProperty("TEXCOORD_0").GetInt32()].GetProperty("bufferView").GetInt32()];
        int uvOffset = uvView.GetProperty("byteOffset").GetInt32();
        Check("pack file: image rows are counted from the top, as the format requires",
            Near(BitConverter.ToSingle(binary, uvOffset + 2 * 8), 1f) && Near(BitConverter.ToSingle(binary, uvOffset + 2 * 8 + 4), 0f));

        System.Text.Json.JsonElement imageView = json.GetProperty("bufferViews")[json.GetProperty("images")[0].GetProperty("bufferView").GetInt32()];
        Check("pack file: the colour image is embedded byte for byte",
            binary.AsSpan(imageView.GetProperty("byteOffset").GetInt32(), imageView.GetProperty("byteLength").GetInt32()).SequenceEqual(image));

        // The triangle list is written as it is: counter-clockwise seen from outside.
        System.Text.Json.JsonElement indexView = json.GetProperty("bufferViews")[0];
        int[] indices = new int[6];
        Buffer.BlockCopy(binary, indexView.GetProperty("byteOffset").GetInt32(), indices, 0, 24);
        Check("pack file: triangles keep their order", indices.SequenceEqual(square.Indices));

        ScanMesh coloured = ScanReader.Read(Path.Combine(temp, "text.ply"));
        MeshOps.ComputeNormals(coloured);
        GlbWriter.Write(Path.Combine(temp, "coloured.glb"), coloured, "coloured");
        (System.Text.Json.JsonElement cjson, byte[] cbinary, bool cok) = ReadGlb(Path.Combine(temp, "coloured.glb"));
        System.Text.Json.JsonElement cattr = cjson.GetProperty("meshes")[0].GetProperty("primitives")[0].GetProperty("attributes");
        System.Text.Json.JsonElement colour = cjson.GetProperty("accessors")[cattr.GetProperty("COLOR_0").GetInt32()];
        int colourOffset = cjson.GetProperty("bufferViews")[colour.GetProperty("bufferView").GetInt32()].GetProperty("byteOffset").GetInt32();
        Check("pack file: per-point colour is written, converted from screen values to linear light",
            cok && colour.GetProperty("normalized").GetBoolean() && BitConverter.ToUInt16(cbinary, colourOffset) == 65535
            && BitConverter.ToUInt16(cbinary, colourOffset + 2) == 0 && BitConverter.ToUInt16(cbinary, colourOffset + 6) == 65535
            // sRGB 20/255 is about 0.00700 in linear light.
            && Math.Abs(BitConverter.ToUInt16(cbinary, colourOffset + 3 * 8 + 2) / 65535.0 - 0.00700) < 0.0002);

        ScanMesh plain = ScanReader.Read(Path.Combine(temp, "binary.stl"));
        MeshOps.ComputeNormals(plain);
        GlbWriter.Write(Path.Combine(temp, "plain.glb"), plain, "plain");
        Check("pack file: a scan with no colour gets no material, so the app's neutral tone applies",
            !ReadGlb(Path.Combine(temp, "plain.glb")).Json.TryGetProperty("materials", out _));
        Check("pack file: no temporary file is left behind", !File.Exists(path + ".writing"));
    }

    /// <summary>A flat grid of squares in the z = 0 plane, with one point lifted by a known height.</summary>
    private static ScanMesh Grid(int side, float bump)
    {
        ScanMesh mesh = new() { Positions = new float[(side + 1) * (side + 1) * 3], Indices = new int[side * side * 6] };
        for (int y = 0; y <= side; y++)
            for (int x = 0; x <= side; x++)
            {
                int i = (y * (side + 1) + x) * 3;
                mesh.Positions[i] = x;
                mesh.Positions[i + 1] = y;
            }
        int k = 0;
        for (int y = 0; y < side; y++)
            for (int x = 0; x < side; x++)
            {
                int a = y * (side + 1) + x, b = a + 1, c = a + side + 1, d = c + 1;
                foreach (int index in new[] { a, b, d, a, d, c }) mesh.Indices[k++] = index;
            }
        int middle = (side / 2 * (side + 1) + side / 2) * 3;
        mesh.Positions[middle + 2] = bump;
        return mesh;
    }

    private static void Deviation()
    {
        // The original has a bump 0.4 high; the "reduced" surface is the same sheet without it:
        // two big triangles. The measured distance must be the bump's height.
        ScanMesh original = Grid(20, 0.4f);
        ScanMesh flat = new()
        {
            Positions = new float[] { 0, 0, 0, 20, 0, 0, 20, 20, 0, 0, 20, 0 },
            Indices = new[] { 0, 1, 2, 0, 2, 3 },
        };
        (double largest, double median, int checkedPoints, double shareBeyond) = MeshOps.MeasureDeviation(original, flat);
        Check("reduction check: the largest distance found is the height of the bump that was lost",
            Math.Abs(largest - 0.4) < 1e-6 && median < 1e-9 && checkedPoints == original.VertexCount);
        Check("reduction check: the share of points beyond the tolerance is counted (one point of 441)",
            Math.Abs(shareBeyond - 1.0 / 441.0) < 1e-9);

        (double same, _, _, double noneBeyond) = MeshOps.MeasureDeviation(original, original);
        Check("reduction check: a surface compared with itself is at distance zero", same < 1e-6 && noneBeyond == 0);

        // A point off the edge of the reduced surface: distance is to the nearest edge, not to the plane.
        ScanMesh beyond = new() { Positions = new float[] { 23, 24, 0 }, Indices = Array.Empty<int>() };
        Check("reduction check: distance to the nearest edge or corner is measured correctly",
            Math.Abs(MeshOps.MeasureDeviation(beyond, flat).Largest - 5.0) < 1e-6);
    }

    private sealed class FakeServices : IImportServices
    {
        public int ReduceCalls, TextureCalls;
        public int[] Reduce(ScanMesh mesh, int targetTriangles)
        {
            ReduceCalls++;
            return mesh.Indices.Take(targetTriangles * 3).ToArray();
        }
        public PreparedTexture PrepareTexture(string path, int maxSide)
        {
            TextureCalls++;
            return new PreparedTexture(File.ReadAllBytes(path), "image/png", 2, 2, "Used as it is.");
        }
    }

    private static string CopyPack(ContentPack pack, string temp, string name)
    {
        string copy = Path.Combine(temp, name, "packs", "human-adult");
        Directory.CreateDirectory(Path.Combine(copy, "strings"));
        foreach (string file in new[] { "pack.json", "bones.json", "groups.json", "specimens.json", "landmarks.json", "joints.json", "facts.json", Path.Combine("strings", "en.json") })
        {
            if (File.Exists(Path.Combine(pack.Directory, file))) File.Copy(Path.Combine(pack.Directory, file), Path.Combine(copy, file));
        }
        foreach (Specimen existing in pack.Specimens)
        {
            foreach (string mesh in new[] { existing.Meshes.Display, existing.Meshes.Inspect }.Where(m => m.Length > 0))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(copy, mesh))!);
                File.WriteAllBytes(Path.Combine(copy, mesh), new byte[] { 0 });
            }
        }
        return copy;
    }

    private static void Pipeline(ContentPack pack, string temp)
    {
        string copy = CopyPack(pack, temp, "pipeline");
        string project = Path.GetFullPath(Path.Combine(copy, "..", ".."));
        string downloads = Path.Combine(project, "downloads", "Example_Lab", "vomer");
        Directory.CreateDirectory(downloads);
        foreach (string file in new[] { "square.obj", "square.mtl", "square tex.png" })
            File.Copy(Path.Combine(temp, file), Path.Combine(downloads, file));
        string recordsBefore = File.ReadAllText(Path.Combine(copy, "specimens.json"));
        int countBefore = pack.Specimens.Count;

        ImportRequest request = new()
        {
            ScanFile = Path.Combine(downloads, "square.obj"), BoneId = "vomer", Source = "Example Lab", PageUrl = "https://example.org/vomer",
            Licence = "CC BY 4.0", LicenceConfirmed = true, RealBoneConfirmed = true, Attribution = "\"Vomer\" by Example Lab", Method = "laser scan",
            Units = "cm", Downloaded = "2026-11-28",
        };
        FakeServices services = new();
        List<string> stages = new();
        ImportOutcome outcome = ImportPipeline.Run(request, copy, services, stages.Add);
        if (!outcome.Ok) Console.WriteLine("  " + outcome.Error);
        Check("import: a textured scan imports", outcome.Ok && outcome.SpecimenId == "vomer_example_lab" && stages.Count >= 3);
        string glb = Path.Combine(copy, "specimens", "vomer_example_lab", "display.glb");
        Check("import: the pack file is written where the record says", File.Exists(glb));
        (System.Text.Json.JsonElement json, _, bool wellFormed) = ReadGlb(glb);
        System.Text.Json.JsonElement positions = json.GetProperty("accessors")[1];
        Check("import: coordinates were converted from centimetres to millimetres",
            wellFormed && positions.GetProperty("max")[0].GetDouble() == 100.0);
        Check("import: the colour image named by the scan was used, and small scans are not reduced",
            services.TextureCalls == 1 && services.ReduceCalls == 0 && json.TryGetProperty("images", out _));
        ContentPack after = PackLoader.Load(copy).Pack!;
        Specimen record = after.Specimens.First(s => s.Id == "vomer_example_lab");
        Check("import: the record says what was done and where the original is, without this computer's folder names",
            after.Specimens.Count == countBefore + 1 && record.Provenance.Units.Contains("converted from cm")
            && record.Provenance.Notes.Contains("downloads/Example_Lab/vomer/square.obj") && !record.Provenance.Notes.Contains(temp)
            && record.Provenance.Resolution.Contains("2 triangles") && record.Provenance.Resolution.Contains("colour texture"));
        Check("import: earlier records are untouched, letter for letter",
            File.ReadAllText(Path.Combine(copy, "specimens.json")).StartsWith(recordsBefore.TrimEnd().TrimEnd('}').TrimEnd().TrimEnd(']').TrimEnd()));

        // A second scan of the same bone from the same source gets its own id and folder.
        ImportOutcome second = ImportPipeline.Run(request, copy, services);
        Check("import: a second scan of the same bone gets its own id", second.Ok && second.SpecimenId == "vomer_example_lab_2");

        // A dense scan is reduced to the budget, and the result is measured.
        string dense = Path.Combine(temp, "dense.ply");
        ScanMesh grid = Grid(10, 0f);
        using (StreamWriter writer = new(dense))
        {
            writer.Write($"ply\nformat ascii 1.0\nelement vertex {grid.VertexCount}\nproperty float x\nproperty float y\nproperty float z\nelement face {grid.TriangleCount}\nproperty list uchar int vertex_indices\nend_header\n");
            for (int i = 0; i < grid.VertexCount; i++) writer.Write($"{grid.Positions[i * 3]} {grid.Positions[i * 3 + 1]} {grid.Positions[i * 3 + 2]}\n");
            for (int t = 0; t < grid.TriangleCount; t++) writer.Write($"3 {grid.Indices[t * 3]} {grid.Indices[t * 3 + 1]} {grid.Indices[t * 3 + 2]}\n");
        }
        ImportRequest denseRequest = new()
        {
            ScanFile = dense, BoneId = "hyoid", Source = "Example Lab", Licence = "CC0", LicenceConfirmed = true, RealBoneConfirmed = true,
            Attribution = "Example Lab", Method = "micro-CT", Units = "mm",
        };
        ImportOutcome reduced = ImportPipeline.Run(denseRequest, copy, services, null, triangleBudget: 50);
        Specimen denseRecord = PackLoader.Load(copy).Pack!.Specimens.First(s => s.Id == reduced.SpecimenId);
        Check("import: a scan over the limit is reduced, and the record states both counts and the measured distance",
            reduced.Ok && services.ReduceCalls == 1 && denseRecord.Provenance.Resolution == "source mesh 200 triangles; display mesh 50 triangles; no colour"
            && denseRecord.Provenance.Notes.Contains("Measured from the scan to the reduced surface") && denseRecord.Provenance.Notes.Contains("no point was moved"));
        Check("import: a file outside the project is recorded by name only, and the summary says to keep a copy",
            denseRecord.Provenance.Notes.Contains("Original file: dense.ply.") && reduced.Summary.Any(l => l.Contains("outside the project folder")));

        // ---- Scale: do the units come from the file, from a person's check, or from neither?
        ModelSettings Settled(string id) => ModelSettingsStore.Load(Path.Combine(copy, "specimens", id, ModelSettingsStore.FileName), out _);
        ModelScale plain = Settled("vomer_example_lab").Scale;
        Check("import: a file that states no units is brought in as chosen, and its scale is recorded as not confirmed",
            File.Exists(Path.Combine(copy, "specimens", "vomer_example_lab", ModelSettingsStore.FileName)) && !plain.Confirmed && plain.Units == "cm" && plain.ImportedAs == "cm"
            && plain.Factor == 1.0 && plain.Note.Contains("does not say") && outcome.Summary.Any(l => l.StartsWith("Scale not confirmed"))
            && record.Provenance.Notes.Contains("Scale not confirmed at import"));
        string Obj(string name, string comment)
        {
            string path = Path.Combine(downloads, name);
            File.WriteAllText(path, comment + "\nv 0 0 0\nv 10 0 0\nv 10 10 0\nv 0 10 0\nf 1 2 3\nf 1 3 4\n");
            return path;
        }
        request.ScanFile = Obj("checked.obj", "# a scan");
        request.UnitsChecked = true;
        ImportOutcome checkedByPerson = ImportPipeline.Run(request, copy, services);
        ModelScale person = Settled(checkedByPerson.SpecimenId).Scale;
        Check("import: units a person says they have checked are recorded as confirmed by a person",
            checkedByPerson.Ok && person.Confirmed && person.ConfirmedBy == ModelScale.ByPerson && person.Units == "cm" && !checkedByPerson.Summary.Any(l => l.Contains("not confirmed")));
        request.UnitsChecked = false;
        request.ScanFile = Obj("stated.obj", "# Exported by a scanner\n# Units: mm");
        request.Units = "mm";
        ImportOutcome fromFile = ImportPipeline.Run(request, copy, services);
        ModelScale byFile = Settled(fromFile.SpecimenId).Scale;
        Check("import: units the file states, giving a believable size, are recorded as confirmed by the file",
            fromFile.Ok && byFile.ConfirmedBy == ModelScale.ByFile && byFile.Units == "mm" && byFile.Note.Contains("comment in the file says millimetres"));
        request.Units = "cm";
        ImportOutcome disagreed = ImportPipeline.Run(request, copy, services);
        ModelScale other = Settled(disagreed.SpecimenId).Scale;
        Check("import: brought in as other units than the file states, the scale is not confirmed and the record says why",
            disagreed.Ok && !other.Confirmed && other.Units == "cm" && other.Note.Contains("states millimetres") && other.Note.Contains("brought in as centimetres"));
        request.ScanFile = Obj("huge.obj", "# units = m");
        request.Units = "m";
        ImportOutcome huge = ImportPipeline.Run(request, copy, services);
        Check("import: stated units that give a size no bone has are not taken as confirmed",
            huge.Ok && !Settled(huge.SpecimenId).Scale.Confirmed && Settled(huge.SpecimenId).Scale.Note.Contains("not a size a bone has"));
        // Read from a folder, the units were given for the whole folder: a file's own believable statement comes first.
        request.ScanFile = Obj("folder-cm.obj", "# File units: centimeters");
        request.Units = "mm";
        request.PreferUnitsInFile = true;
        ImportOutcome preferred = ImportPipeline.Run(request, copy, services);
        (System.Text.Json.JsonElement preferredJson, _, _) = ReadGlb(Path.Combine(copy, "specimens", preferred.SpecimenId, "display.glb"));
        Check("import: read from a folder, a file's own stated units are used in place of the folder's",
            preferred.Ok && Settled(preferred.SpecimenId).Scale is { ConfirmedBy: ModelScale.ByFile, Units: "cm", ImportedAs: "cm" }
            && preferredJson.GetProperty("accessors")[1].GetProperty("max")[0].GetDouble() == 100.0
            && PackLoader.Load(copy).Pack!.Specimens.First(x => x.Id == preferred.SpecimenId).Provenance.Units.Contains("converted from cm"));
        request.ScanFile = Obj("folder-m.obj", "# units: m");
        request.Units = "mm";
        ImportOutcome notPreferred = ImportPipeline.Run(request, copy, services);
        Check("import: but not when they would give a size no bone has: the folder's units stand, unconfirmed",
            notPreferred.Ok && Settled(notPreferred.SpecimenId).Scale is { Confirmed: false, Units: "mm" });
        request.PreferUnitsInFile = false;
        request.Units = "cm";
        request.ScanFile = Path.Combine(downloads, "square.obj");

        // Refusals leave the pack exactly as it was.
        string snapshot = File.ReadAllText(Path.Combine(copy, "specimens.json"));
        int folders = Directory.GetDirectories(Path.Combine(copy, "specimens")).Length;
        request.Licence = "CC BY-NC 4.0";
        Check("import: a non-commercial licence is refused", !ImportPipeline.Run(request, copy, services).Ok);
        request.Licence = "CC BY 4.0";
        request.ScanFile = Path.Combine(temp, "bad.obj");
        ImportOutcome broken = ImportPipeline.Run(request, copy, services);
        Check("import: a damaged scan file is refused with a reason", !broken.Ok && broken.Error.Length > 0);
        File.WriteAllText(Path.Combine(temp, "cloud.ply"), "ply\nformat ascii 1.0\nelement vertex 3\nproperty float x\nproperty float y\nproperty float z\nend_header\n0 0 0\n1 0 0\n0 1 0\n");
        request.ScanFile = Path.Combine(temp, "cloud.ply");
        ImportOutcome cloud = ImportPipeline.Run(request, copy, services);
        Check("import: a point cloud with no surface is refused", !cloud.Ok && cloud.Error.Contains("no triangles"));
        Check("import: refused imports change nothing in the pack",
            File.ReadAllText(Path.Combine(copy, "specimens.json")) == snapshot
            && Directory.GetDirectories(Path.Combine(copy, "specimens")).Length == folders);
    }

    private static void WriteZip(string path, params (string Name, byte[] Bytes)[] entries)
    {
        using System.IO.Compression.ZipArchive zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create);
        foreach ((string name, byte[] bytes) in entries)
        {
            using Stream stream = zip.CreateEntry(name).Open();
            stream.Write(bytes);
        }
    }

    private static void Archives(string temp)
    {
        // The shape of a real download: a zip holding source/<name>.zip, which holds the scan.
        string work = Path.Combine(temp, "archives");
        Directory.CreateDirectory(work);
        byte[] small = File.ReadAllBytes(Path.Combine(temp, "binary.stl"));
        byte[] larger = small.Concat(new byte[200]).ToArray();
        string innerZip = Path.Combine(work, "inner.zip");
        WriteZip(innerZip, ("Team 9 Femur.stl", larger), ("notes/readme.txt", new byte[] { 1 }));
        string outer = Path.Combine(work, "human-femur.zip");
        WriteZip(outer, ("source/Team 9 Femur.zip", File.ReadAllBytes(innerZip)), ("preview.stl", small), ("textures/skin.fbx", new byte[] { 2 }));

        List<string> said = new();
        ExtractResult result = ArchiveExtractor.Extract(outer, said.Add);
        string expected = Path.Combine(work, "human-femur", "source", "Team 9 Femur", "Team 9 Femur.stl");
        Check("archive: a zip inside a zip is unpacked all the way, into folders named after each archive",
            result.Folder == Path.Combine(work, "human-femur") && File.Exists(expected) && File.ReadAllBytes(expected).SequenceEqual(larger));
        Check("archive: scan files are reported, the largest first; other kinds are named",
            result.ScanFiles.Count == 2 && result.ScanFiles[0] == expected && result.OtherKinds.SequenceEqual(new[] { ".fbx", ".txt" }));
        Check("archive: the archive itself is left in place, and progress is reported", File.Exists(outer) && said.Count > 0 && result.FilesWritten == 5);

        ExtractResult again = ArchiveExtractor.Extract(outer);
        Check("archive: unpacking a second time writes nothing new", again.FilesWritten == 0 && again.FilesAlreadyThere == 5 && again.ScanFiles.Count == 2);

        // An archive that tries to write outside its own folder is refused, and writes nothing there.
        string hostile = Path.Combine(work, "hostile.zip");
        WriteZip(hostile, ("../escaped.stl", small));
        Check("archive: a file that would land outside the archive's folder is refused",
            Throws<InvalidDataException>(() => ArchiveExtractor.Extract(hostile)) && !File.Exists(Path.Combine(work, "escaped.stl")));

        File.WriteAllText(Path.Combine(work, "notzip.zip"), "hello");
        Check("archive: a file that is not a zip is refused with a reason", Throws<InvalidDataException>(() => ArchiveExtractor.Extract(Path.Combine(work, "notzip.zip"))));

        string empty = Path.Combine(work, "pictures.zip");
        WriteZip(empty, ("a.fbx", new byte[] { 1 }), ("b.png", new byte[] { 1 }));
        ExtractResult none = ArchiveExtractor.Extract(empty);
        Check("archive: an archive with no readable scan says what it holds instead", none.ScanFiles.Count == 0 && none.OtherKinds.SequenceEqual(new[] { ".fbx", ".png" }));
    }

    private static void Downloads(string temp)
    {
        string root = Path.Combine(temp, "dl-project", "downloads");
        Directory.CreateDirectory(Path.Combine(root, "UNCG Imaging Lab"));
        Directory.CreateDirectory(Path.Combine(root, "Eric_Bauer"));
        Equal("downloads: an author's existing folder is reused whatever its spelling", Path.Combine(root, "UNCG Imaging Lab"), DownloadsFolder.AuthorFolder(root, "UNCG_imaging lab"));
        Equal("downloads: a new author gets a folder with underscores", Path.Combine(root, "Some_New_Author"), DownloadsFolder.AuthorFolder(root, "Some New  Author"));
        Equal("downloads: characters a folder cannot hold are dropped", Path.Combine(root, "A_B"), DownloadsFolder.AuthorFolder(root, "A/B"));

        string browser = Path.Combine(temp, "dl-browser");
        Directory.CreateDirectory(browser);
        File.WriteAllText(Path.Combine(browser, "human-femur.zip"), "old");
        File.SetLastWriteTimeUtc(Path.Combine(browser, "human-femur.zip"), DateTime.UtcNow.AddHours(-2));
        File.WriteAllText(Path.Combine(browser, "human-femur (1).zip"), "newer");
        File.WriteAllText(Path.Combine(browser, "human-femur-left.zip"), "another model");
        Equal("downloads: the newest archive named after the model is found, not a model with a longer name",
            Path.Combine(browser, "human-femur (1).zip"), DownloadsFolder.FindArchive("human-femur", new[] { Path.Combine(temp, "no-such-folder"), browser }));
        Equal("downloads: nothing is found when there is no such archive", "", DownloadsFolder.FindArchive("human-tibia", new[] { browser }));

        string author = Path.Combine(root, "Eric_Bauer");
        string placed = DownloadsFolder.Place(Path.Combine(browser, "human-femur (1).zip"), root, author);
        Check("downloads: an archive from outside is copied into the author's folder, and the original is left alone",
            placed == Path.Combine(author, "human-femur (1).zip") && File.ReadAllText(placed) == "newer" && File.Exists(Path.Combine(browser, "human-femur (1).zip")));
        Equal("downloads: an archive already in the project stays where it is", placed, DownloadsFolder.Place(placed, root, author));
        Equal("downloads: the author folder of a file is worked out from its place", author,
            DownloadsFolder.AuthorFolderOf(root, Path.Combine(author, "human-femur", "source", "Femur.stl")));
        Equal("downloads: a file outside the downloads folder has no author folder", "", DownloadsFolder.AuthorFolderOf(root, Path.Combine(browser, "x.stl")));

        string line = "\"Human Femur\" (https://example.org/femur) by Eric Bauer is licensed under Creative Commons Attribution (http://creativecommons.org/licenses/by/4.0/).";
        File.WriteAllText(Path.Combine(author, "credits.txt"), "A note.\n\"Human Tibia\" (https://example.org/tibia) by Eric Bauer is licensed under CC.");
        Check("downloads: a credit line is added to the author's file on its own line",
            DownloadsFolder.AddCredit(author, line, "https://example.org/femur")
            && File.ReadAllText(Path.Combine(author, "credits.txt")).EndsWith("licensed under CC.\n" + line + "\n"));
        Check("downloads: a model already credited is not added twice",
            !DownloadsFolder.AddCredit(author, line, "https://example.org/femur") && !DownloadsFolder.AddCredit(author, "different words", "https://example.org/tibia"));
    }

    /// <summary>Stands in for the network: answers each address from a table.</summary>
    private sealed class FakeWeb : System.Net.Http.HttpMessageHandler
    {
        public readonly Dictionary<string, (int Status, string Body, string Location)> Pages = new();
        public readonly List<string> Asked = new();
        /// <summary>Files served as bytes, with the length a real server would announce.</summary>
        public readonly Dictionary<string, (byte[] Bytes, long AnnouncedLength)> Files = new();
        /// <summary>The sign-in sent with each request, by address; empty when none was sent.</summary>
        public readonly Dictionary<string, string> SignIn = new();
        protected override System.Threading.Tasks.Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request, System.Threading.CancellationToken cancel)
        {
            string address = request.RequestUri!.ToString();
            Asked.Add(address);
            SignIn[address] = request.Headers.TryGetValues("Authorization", out IEnumerable<string>? sent) ? string.Join(",", sent) : "";
            if (Files.TryGetValue(address, out (byte[] Bytes, long AnnouncedLength) file))
            {
                System.Net.Http.ByteArrayContent content = new(file.Bytes);
                content.Headers.ContentLength = file.AnnouncedLength;
                return System.Threading.Tasks.Task.FromResult(new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = content, RequestMessage = request });
            }
            if (!Pages.TryGetValue(address, out (int Status, string Body, string Location) page)) page = (404, "{\"detail\":\"Not found.\"}", "");
            System.Net.Http.HttpResponseMessage response = new((System.Net.HttpStatusCode)page.Status) { Content = new System.Net.Http.StringContent(page.Body), RequestMessage = request };
            if (page.Location.Length > 0) response.Headers.Location = new Uri(page.Location);
            return System.Threading.Tasks.Task.FromResult(response);
        }
    }

    /// <summary>A model record with the same keys Sketchfab's data service returns.</summary>
    internal static string SketchfabRecord(string uid, string slug, string name, string description, string licenceSlug, string licenceFullName, string licenceUrl, int faces, string[] tags) =>
        System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["animationCount"] = 0, ["categories"] = Array.Empty<object>(), ["commentCount"] = 2, ["createdAt"] = "2017-11-05T20:33:18.968994",
            ["embedUrl"] = $"https://sketchfab.com/models/{uid}/embed", ["faceCount"] = faces, ["isAgeRestricted"] = false,
            ["license"] = licenceSlug.Length == 0 ? null : new Dictionary<string, object?>
            {
                ["uri"] = "https://api.sketchfab.com/v3/licenses/x", ["label"] = licenceFullName.Replace("Creative Commons", "CC"), ["fullName"] = licenceFullName,
                ["requirements"] = "Author must be credited.", ["url"] = licenceUrl, ["slug"] = licenceSlug,
            },
            ["name"] = name, ["publishedAt"] = "2017-11-10T21:59:10.090734", ["staffpickedAt"] = null,
            ["tags"] = tags.Select(t => new Dictionary<string, object?> { ["name"] = t, ["slug"] = t, ["uri"] = "https://api.sketchfab.com/v3/tags/" + t }).ToArray(),
            ["thumbnails"] = new Dictionary<string, object?>
            {
                ["images"] = new object[]
                {
                    new Dictionary<string, object?> { ["uid"] = "t1", ["width"] = 1920, ["height"] = 1080, ["size"] = 90000, ["url"] = $"https://media.sketchfab.com/models/{uid}/thumbnails/t/big.jpeg" },
                    new Dictionary<string, object?> { ["uid"] = "t2", ["width"] = 448, ["height"] = 252, ["size"] = 9000, ["url"] = $"https://media.sketchfab.com/models/{uid}/thumbnails/t/mid.jpeg" },
                    new Dictionary<string, object?> { ["uid"] = "t3", ["width"] = 400, ["height"] = 225, ["size"] = 9000, ["url"] = "https://example.org/elsewhere.jpeg" },
                    new Dictionary<string, object?> { ["uid"] = "t4", ["width"] = 50, ["height"] = 28, ["size"] = 900, ["url"] = $"https://media.sketchfab.com/models/{uid}/thumbnails/t/tiny.jpeg" },
                },
            }, ["uid"] = uid,
            ["uri"] = "https://api.sketchfab.com/v3/models/" + uid,
            ["user"] = new Dictionary<string, object?> { ["uid"] = "u1", ["username"] = "ebauer4", ["displayName"] = "Eric Bauer", ["account"] = "pro", ["profileUrl"] = "https://sketchfab.com/ebauer4" },
            ["vertexCount"] = faces / 2, ["viewCount"] = 100, ["viewerUrl"] = $"https://sketchfab.com/3d-models/{slug}-{uid}", ["isDownloadable"] = true, ["isProtected"] = false,
            ["description"] = description, ["price"] = null, ["downloadCount"] = 5, ["source"] = "website", ["pbrType"] = null, ["textureCount"] = 0, ["materialCount"] = 1,
        });

    private static void Sketchfab()
    {
        const string femurUid = "a9c1f1a88b104c3fbfe975fa10b31b31", atlasUid = "03657338956d41158be94cf19b150402", oldUid = "548132dc5a0a423581e2cba2014ea521";

        Check("sketchfab: the model id is picked out of a page address, with or without extras",
            SketchfabSource.TryGetUid($"https://sketchfab.com/3d-models/human-femur-{femurUid}", out string a) && a == femurUid
            && SketchfabSource.TryGetUid($"https://sketchfab.com/3d-models/human-femur-{femurUid}/embed?autostart=1", out string b) && b == femurUid
            && SketchfabSource.TryGetUid($"https://sketchfab.com/models/{femurUid.ToUpperInvariant()}", out string c) && c == femurUid);
        Check("sketchfab: other addresses are not taken for model pages",
            !SketchfabSource.TryGetUid("https://sketchfab.com/ebauer4/collections/human-bones", out _)
            && !SketchfabSource.TryGetUid($"https://example.org/3d-models/x-{femurUid}", out _)
            && !SketchfabSource.TryGetUid("not an address", out _) && !SketchfabSource.IsSketchfabAddress("https://notsketchfab.com/x"));

        FakeWeb web = new();
        web.Pages["https://api.sketchfab.com/v3/models/" + femurUid] = (200, SketchfabRecord(femurUid, "human-femur", "Human Femur",
            "Real human femur.  Scanned and annotated by students in Dr. Eric Bauer’s human anatomy lab at Elon University, North Carolina, USA.",
            "by", "Creative Commons Attribution", "http://creativecommons.org/licenses/by/4.0/", 3471810, new[] { "femur", "anatomy", "einscan", "anatomy-human", "human" }), "");
        web.Pages["https://api.sketchfab.com/v3/models/" + atlasUid] = (200, SketchfabRecord(atlasUid, "human-atlas-c1-vertebra", "Human Atlas C1 vertebra",
            "Human cervical vertebra C1, aka Atlas. Scanned and annotated by students. This scan was of a plastic model, not a real bone and should be paired with the Axis bone in this collection. The skull sits atop this bone.",
            "by", "Creative Commons Attribution", "http://creativecommons.org/licenses/by/4.0/", 2068520, new[] { "atlas", "einscan-s", "afinia", "es360" }), "");
        web.Pages["https://api.sketchfab.com/v3/models/" + oldUid] = (200, SketchfabRecord(oldUid, "human-humerus", "Human Humerus",
            "Real human humerus bone. Afinia/einscan of humerus. Select annotated features.",
            "by-nc-nd", "Creative Commons Attribution-NonCommercial-NoDerivs", "http://creativecommons.org/licenses/by-nc-nd/4.0/", 837221, new[] { "human-bone-humerus-anatomy-afinia-einscan-s" }), "");
        web.Pages["https://skfb.ly/6abcD"] = (302, "", $"https://sketchfab.com/3d-models/human-femur-{femurUid}");
        web.Pages["https://skfb.ly/away"] = (302, "", "https://example.org/somewhere-else");

        SourceRecord femur = SketchfabSource.LookUpAsync($"https://sketchfab.com/3d-models/human-femur-{femurUid}", web).GetAwaiter().GetResult();
        Check("sketchfab: title, author, page address, name in the address and triangle count are read",
            femur is { Title: "Human Femur", Author: "Eric Bauer", Slug: "human-femur", Triangles: 3471810, Downloadable: true, Published: "2017-11-10" }
            && femur.PageUrl == $"https://sketchfab.com/3d-models/human-femur-{femurUid}");
        Equal("sketchfab: the licence is read from the record", "CC BY 4.0", femur.Licence);
        Equal("sketchfab: the credit line is built in the site's own form",
            $"\"Human Femur\" (https://sketchfab.com/3d-models/human-femur-{femurUid}) by Eric Bauer is licensed under Creative Commons Attribution (http://creativecommons.org/licenses/by/4.0/).",
            femur.CreditLine);
        Check("sketchfab: the credit line reads back to the same author, address and licence",
            CreditLine.Parse(femur.CreditLine) is { Author: "Eric Bauer", Licence: "CC BY 4.0" } parsed && parsed.PageUrl == femur.PageUrl);
        Check("sketchfab: a page that says 'real human femur' is noted as saying so", femur.SaysReal && femur.NotRealWording == "");
        Check("sketchfab: the page's picture nearest 400 pixels wide is chosen, and only from Sketchfab's own servers",
            femur.ThumbnailUrl == $"https://media.sketchfab.com/models/{femurUid}/thumbnails/t/mid.jpeg");
        Equal("sketchfab: the sentence in which the page says the bone is real is kept", "Real human femur.", femur.RealWording);
        string details = femur.Details("2026-11-28");
        Check("sketchfab: the details kept with the scan give the date read, date published, counts, licence, account, tags and the page's wording",
            details.StartsWith("From Sketchfab's record for the page, read on 2026-11-28: published 2017-11-10; 3,471,810 triangles and 1,735,905 points; "
                + "licence Creative Commons Attribution (http://creativecommons.org/licenses/by/4.0/); author's account \"ebauer4\"; tags femur, anatomy, einscan, anatomy-human, human.")
            && details.EndsWith("The page says: \"Real human femur.\""));
        Check("sketchfab: a long sentence is cut down to the words around 'real'",
            SketchfabSource.RealSentence(new string('x', 200) + " and this is a real human tibia from the teaching collection " + new string('y', 200) + ".") is { Length: < 160 } cut
            && cut.Contains("real human tibia") && cut.StartsWith("…") && cut.EndsWith("…"));
        Check("sketchfab: a picture is only ever fetched from Sketchfab's servers",
            Throws<InvalidOperationException>(() => SketchfabSource.FetchPictureAsync("https://example.org/a.jpeg", web).GetAwaiter().GetResult()));
        Check("sketchfab: the scanning method is suggested from the page's tags, with the tag named",
            femur.SuggestedMethod == "Structured-light scan" && femur.SuggestedMethodBasis == "einscan");

        SourceRecord atlas = SketchfabSource.LookUpAsync($"https://sketchfab.com/3d-models/human-atlas-c1-vertebra-{atlasUid}", web).GetAwaiter().GetResult();
        Check("sketchfab: a page that says the scan is of a plastic model is caught, and its sentence kept to show",
            !atlas.SaysReal && atlas.NotRealWording.StartsWith("This scan was of a plastic model, not a real bone"));

        SourceRecord old = SketchfabSource.LookUpAsync($"https://sketchfab.com/models/{oldUid}", web).GetAwaiter().GetResult();
        Check("sketchfab: a non-commercial, no-changes licence is read as such and then refused by the rules",
            old.Licence == "CC BY-NC-ND 4.0" && !ImportRules.CheckLicence(old.Licence, false).Allowed);

        SourceRecord viaShort = SketchfabSource.LookUpAsync("https://skfb.ly/6abcD", web).GetAwaiter().GetResult();
        Check("sketchfab: a short link is followed to the model", viaShort.Uid == femurUid);
        Check("sketchfab: a short link that leads away from Sketchfab is not followed",
            Throws<InvalidOperationException>(() => SketchfabSource.LookUpAsync("https://skfb.ly/away", web).GetAwaiter().GetResult())
            && !web.Asked.Contains("https://example.org/somewhere-else"));
        Check("sketchfab: a model that does not exist is reported in plain words",
            Throws<InvalidOperationException>(() => SketchfabSource.LookUpAsync("https://sketchfab.com/models/" + new string('f', 32), web).GetAwaiter().GetResult()));
        Check("sketchfab: an address from another site is refused before anything is asked",
            Throws<InvalidOperationException>(() => SketchfabSource.LookUpAsync("https://example.org/model", web).GetAwaiter().GetResult()));

        Check("sketchfab: 'a real skull, not a model' counts as saying real",
            SketchfabSource.ReadRealBoneWording("A fetal human skull captured using Agisoft Photoscan, based on 50 photos. This is a real skull, not a model.") is { SaysReal: true, NotRealWording: "" });
        Check("sketchfab: a page that says neither way is left undecided",
            SketchfabSource.ReadRealBoneWording("Human fetal skull, scanned with Einscan system. This is the same fetal skull as in my other Sketchfab model.") is { SaysReal: false, NotRealWording: "" });
        Check("sketchfab: 'cast' and 'replica' are caught; 'the hole is real, not an artifact' is not",
            SketchfabSource.ReadRealBoneWording("A cast of a human femur.").NotRealWording.Length > 0
            && SketchfabSource.ReadRealBoneWording("Museum replica.").NotRealWording.Length > 0
            && SketchfabSource.ReadRealBoneWording("Real human scapula. The hole in the middle of the blade is real, not an artifact.") is { SaysReal: true, NotRealWording: "" });

        SourceRecord two = SketchfabSource.Parse(SketchfabRecord(femurUid, "x", "X", "Scanned with Einscan; the other one used photogrammetry.", "cc0", "CC0 Public Domain", "http://creativecommons.org/publicdomain/zero/1.0/", 10, Array.Empty<string>()));
        Check("sketchfab: when a page names two techniques, none is suggested", two.SuggestedMethod == "" && two.Licence == "CC0");
        SourceRecord ct = SketchfabSource.Parse(SketchfabRecord(femurUid, "x", "X", "Segmented from micro-CT data.", "by-sa", "Creative Commons Attribution-ShareAlike", "http://creativecommons.org/licenses/by-sa/4.0/", 10, new[] { "ct" }));
        Check("sketchfab: micro-CT wins over plain CT, and share-alike is read", ct.SuggestedMethod == "micro-CT" && ct.Licence == "CC BY-SA 4.0");
        SourceRecord store = SketchfabSource.Parse(SketchfabRecord(femurUid, "x", "X", "", "ed", "Editorial", "", 10, Array.Empty<string>()));
        Check("sketchfab: an editorial licence keeps the site's wording and is refused by the rules",
            store.Licence == "Sketchfab Editorial" && !ImportRules.CheckLicence(store.Licence, false).Allowed);
        SourceRecord unlicensed = SketchfabSource.Parse(SketchfabRecord(femurUid, "x", "X", "", "", "", "", 10, Array.Empty<string>()));
        Check("sketchfab: a model with no licence on record gives no licence and no credit line", unlicensed.Licence == "" && unlicensed.CreditLine == "");
        Check("sketchfab: an answer that is not a model record is refused",
            Throws<InvalidOperationException>(() => SketchfabSource.Parse("{\"detail\":\"Not found.\"}")) && Throws<InvalidOperationException>(() => SketchfabSource.Parse("<html>")));
    }

    private static void Pages(ContentPack pack)
    {
        PageReading Read(string title, string description = "", params string[] tags) => PageReading.Read(pack,
            new SourceRecord { Title = title, Description = description, Tags = tags.ToList() });

        PageReading femur = Read("Human Femur", "Real human femur.", "femur", "anatomy", "einscan");
        Check("page reading: 'Human Femur' is recognised as the femur, with both sides offered because the page states neither",
            femur.BoneId == "" && femur.Candidates.OrderBy(c => c).SequenceEqual(new[] { "femur_l", "femur_r" }) && femur.Search == "Femur" && !femur.SideStated
            && femur.ReviewNotes.SequenceEqual(new[] { "Side is not stated by the source." }) && femur.Kind == SpecimenKind.Reference);
        PageReading coxa = Read("Right Os Coxa");
        Check("page reading: 'Right Os Coxa' is the right hip bone, side stated", coxa.BoneId == "hip_bone_r" && coxa.SideStated && coxa.ReviewNotes.Count == 0);
        Check("page reading: 'Human Pelvic Bone' is the hip bone too", Read("Human Pelvic Bone").Candidates.OrderBy(c => c).SequenceEqual(new[] { "hip_bone_l", "hip_bone_r" }));
        Check("page reading: a side given in the tags counts", Read("Humerus", "", "humerus", "left").BoneId == "humerus_l");
        Check("page reading: 'left' or 'right' in the description is not taken for the side",
            Read("Human scapula", "The hole in the middle is real. Copy right reserved, left as found.").BoneId == "");

        Check("page reading: the atlas and the axis are recognised by name or number, and have no side",
            Read("Human Atlas C1 vertebra").BoneId == "c1_atlas" && Read("Human Axis C2 vertebra").BoneId == "c2_axis" && Read("C2").BoneId == "c2_axis");
        PageReading c34 = Read("Human Cervical Vertebra (C3 or C4)");
        Check("page reading: 'C3 or C4' offers both and says the source does not settle it",
            c34.BoneId == "" && c34.Candidates.SequenceEqual(new[] { "c3", "c4" }) && c34.ReviewNotes.Count == 1 && c34.ReviewNotes[0].Contains("C3 vertebra or C4 vertebra"));
        Check("page reading: 'T5 or T6' likewise, and T1 is not read into T10 or T12",
            Read("Human Thoracic Vertebra (T5 or T6)").Candidates.SequenceEqual(new[] { "t5", "t6" }) && Read("T12 vertebra").BoneId == "t12" && Read("T1").BoneId == "t1");

        Check("page reading: the trapezium is not the trapezoid, and a longer name is not read as the shorter one inside it",
            Read("Human trapezium").Candidates.All(c => c.StartsWith("trapezium_")) && Read("Trapezoid").Candidates.All(c => c.StartsWith("trapezoid_"))
            && Read("Inferior nasal concha").Candidates.All(c => c.StartsWith("inferior_nasal_concha_")) && Read("Nasal bone").Candidates.All(c => c.StartsWith("nasal_")));
        Check("page reading: 'Zygomatic bone (micro-CT)' is the zygomatic bone", Read("Zygomatic bone (micro-CT)").Candidates.OrderBy(c => c).SequenceEqual(new[] { "zygomatic_l", "zygomatic_r" }));
        Check("page reading: everyday names are understood (collar bone, shoulder blade, kneecap)",
            Read("Collar bone").Candidates.Contains("clavicle_l") && Read("A shoulder blade, right").BoneId == "scapula_r" && Read("Kneecap").Candidates.Contains("patella_r"));
        Check("page reading: a bone named only in the tags is still found", Read("Scan 0042", "", "anatomy", "fibula").Candidates.Contains("fibula_l"));
        Check("page reading: a bone named only in the description is not assumed",
            Read("Scan 0042", "This radius is part of a matching pair with the ulna.").Candidates.Count == 0);
        PageReading pelvis = Read("Human Pelvis");
        Check("page reading: a title naming no single bone says so and assumes nothing", pelvis.BoneId == "" && pelvis.Candidates.Count == 0 && pelvis.Summary.Contains("No single bone"));

        PageReading fetal = Read("Human Fetal Skull v.2", "", "fetal", "skull");
        Check("page reading: 'fetal' in the title makes it a juvenile specimen, with the page's wording as the age",
            fetal.Kind == SpecimenKind.Juvenile && fetal.Age.StartsWith("fetal") && fetal.Candidates.Count == 0);
        Check("page reading: an age in years is read; an adult's age is not taken for juvenile",
            Read("Femur of a child, 8 years old") is { Kind: SpecimenKind.Juvenile } child && child.Age.StartsWith("8 years old")
            && Read("Femur, 45 years old").Kind == SpecimenKind.Reference);
        PageReading broken = Read("Left femur with healed fracture");
        Check("page reading: a condition named in the title makes it pathological and names the word, leaving the diagnosis to be read from the page",
            broken.BoneId == "femur_l" && broken.Kind == SpecimenKind.Pathological && broken.ConditionWord == "fracture");
    }

    private static bool Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return true; }
        catch (Exception) { return false; }
        return false;
    }

    /// <summary>The text with only the first appearance of a part replaced.</summary>
    private static string ReplaceFirst(string text, string part, string with)
    {
        int at = text.IndexOf(part, StringComparison.Ordinal);
        return at < 0 ? text : text[..at] + with + text[(at + part.Length)..];
    }
}
