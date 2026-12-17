// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Bones.Core.Import;

/// <summary>A colour image made ready for a pack file.</summary>
public sealed record PreparedTexture(byte[] Bytes, string MimeType, int Width, int Height, string Note);

/// <summary>The two jobs the importer hands to the engine it runs in.</summary>
public interface IImportServices
{
    /// <summary>
    /// Choose fewer triangles for a very dense scan, using only the scan's own
    /// points. Returns the new triangle list (three point numbers each).
    /// </summary>
    int[] Reduce(ScanMesh mesh, int targetTriangles);

    /// <summary>Read a colour image and, if it is larger than the limit, scale it down.</summary>
    PreparedTexture PrepareTexture(string path, int maxSide);
}

/// <summary>What a scan file holds, shown in the wizard before anything is imported.</summary>
public sealed class ScanFacts
{
    public int Triangles { get; init; }
    public int Points { get; init; }
    public bool HasNormals { get; init; }
    public bool HasTextureCoordinates { get; init; }
    public bool HasPointColours { get; init; }
    public string TexturePath { get; init; } = "";
    /// <summary>Longest side of the box around the scan, in the file's own units.</summary>
    public double LargestDimension { get; init; }
    public string CreditLine { get; init; } = "";
}

public sealed class ImportOutcome
{
    public bool Ok { get; init; }
    public string Error { get; init; } = "";
    public string SpecimenId { get; init; } = "";
    public string BoneId { get; init; } = "";
    /// <summary>Plain-language lines saying what was done to the scan.</summary>
    public List<string> Summary { get; init; } = new();
}

/// <summary>
/// Turns a scan file into a specimen in a content pack: read, convert to
/// millimetres, work out normals if the file has none, reduce if it is too
/// dense to show smoothly, write the pack file, and add the record.
/// </summary>
public static class ImportPipeline
{
    /// <summary>The most triangles a display mesh may have.</summary>
    public const int DisplayTriangleBudget = 500_000;
    /// <summary>When a reduced scan strays further than this from the original, in millimetres, the record says how often.</summary>
    public const double FineDetailTolerance = 0.1;
    /// <summary>The longest side a colour image may have, in pixels.</summary>
    public const int MaxTextureSide = 4096;

    public static ScanFacts Inspect(string scanFile)
    {
        ScanMesh mesh = ScanReader.Read(scanFile);
        return new ScanFacts
        {
            Triangles = mesh.TriangleCount,
            Points = mesh.VertexCount,
            HasNormals = mesh.Normals != null,
            HasTextureCoordinates = mesh.Uvs != null,
            HasPointColours = mesh.Colors != null,
            TexturePath = mesh.TexturePath,
            LargestDimension = mesh.LargestDimension(),
            CreditLine = CreditLine.FindFor(scanFile),
        };
    }

    /// <param name="ownStore">
    /// For a person's own scan: the folder on their computer where their own
    /// scans are kept. The scan is written there and the pack is not touched;
    /// the pack is read only to know the bones.
    /// </param>
    public static ImportOutcome Run(ImportRequest request, string packDirectory, IImportServices services,
        Action<string>? progress = null, int triangleBudget = DisplayTriangleBudget, string? ownStore = null)
    {
        bool own = ownStore != null;
        string target = ownStore ?? packDirectory;
        void Say(string stage) => progress?.Invoke(stage);
        ImportOutcome Fail(string message) => new() { Ok = false, Error = message, BoneId = request.BoneId };
        string N(long value) => value.ToString("N0", CultureInfo.InvariantCulture);

        LoadResult loaded = PackLoader.Load(packDirectory);
        if (loaded.Pack == null) return Fail("The content pack could not be read: " + packDirectory);
        if (loaded.HasErrors) return Fail("The content pack has problems that must be fixed before anything is added to it.");
        List<string> problems = ImportRules.Problems(request, loaded.Pack, own);
        if (problems.Count > 0) return Fail(string.Join(" ", problems));

        // An id of its own among the pack's scans and, for a person's own scan, among theirs too.
        IEnumerable<string> taken = loaded.Pack.Specimens.Select(s => s.Id);
        if (own)
        {
            Directory.CreateDirectory(target);
            taken = taken.Concat(SpecimenStore.Read(target).Select(s => s.Id));
        }
        string id = request.IdSource.Trim().Length > 0 && !own
            ? ImportRules.MakeSpecimenId(request.BoneId.Length > 0 ? request.BoneId : ContentPack.UnknownBoneId, request.IdSource, taken)
            : ImportRules.MakeSpecimenId(request.BoneId.Length > 0 ? request.BoneId : ContentPack.UnknownBoneId,
            own ? "own " + Path.GetFileNameWithoutExtension(request.ScanFile) : request.Source, taken);
        string folder = Path.Combine(target, "specimens", id);
        string meshRelative = $"specimens/{id}/display.glb";
        string recordsPath = Path.Combine(target, SpecimenStore.FileName);
        string? recordsBefore = File.Exists(recordsPath) ? File.ReadAllText(recordsPath) : null;
        bool folderExisted = Directory.Exists(folder);

        try
        {
            // ---- Read.
            Say("Reading the scan file");
            ScanMesh mesh = ScanReader.Read(request.ScanFile);
            if (mesh.TriangleCount == 0)
                return Fail("The file has points but no triangles. A point cloud has to be turned into a surface before it can be imported.");
            if (mesh.Positions.Any(v => float.IsNaN(v) || float.IsInfinity(v)))
                return Fail("The file contains coordinates that are not numbers.");
            int sourceTriangles = mesh.TriangleCount;

            List<string> summary = new();
            // A person's own scan stays on their computer, so its record may say exactly where the file is.
            string original = own ? Path.GetFullPath(request.ScanFile) : DescribePath(request.ScanFile, packDirectory);
            List<string> notes = new() { (request.Origin.Trim().Length > 0 ? request.Origin.Trim() : "Imported with the import wizard.") + " Original file: " + original + "." };
            bool keptInProject = original.Contains('/');
            if (request.FileNote.Trim().Length > 0) notes.Add(request.FileNote.Trim());
            else if (Path.GetExtension(request.ScanFile).ToLowerInvariant() is ".glb" or ".gltf")
                notes.Add("The file is in glTF form, which scans are converted into for showing on the web; it may not be the file the scanner wrote.");
            if (request.SourceCheck.Trim().Length > 0) notes.Add(request.SourceCheck.Trim());

            // ---- Units.
            StatedUnits stated = UnitsInFile.Find(request.ScanFile);
            string units = request.Units.Trim();
            if (request.PreferUnitsInFile && stated.Known && ModelScale.Believable(mesh.LargestDimension() * ImportRules.MillimetresPer(stated.Units)))
            {
                // The record of the scan should name the units actually used.
                units = stated.Units;
                request.Units = units;
            }
            double factor = ImportRules.MillimetresPer(units);
            MeshOps.Scale(mesh, factor);
            if (factor != 1.0)
            {
                summary.Add($"Converted from {units} to millimetres.");
                notes.Add($"Coordinates multiplied by {factor.ToString(CultureInfo.InvariantCulture)} to convert {units} to millimetres.");
            }
            (float[] min, float[] max) = mesh.Bounds();
            string size = string.Join(" x ", new[] { max[0] - min[0], max[1] - min[1], max[2] - min[2] }
                .OrderByDescending(v => v).Select(v => v.ToString(v >= 10 ? "0" : "0.0", CultureInfo.InvariantCulture))) + " mm";
            summary.Add($"Size: {size}.");

            // ---- Scale: do the units come from the file, from a person's check, or from neither?
            ModelScale scale = ModelScale.AtImport(stated, units, request.UnitsChecked,
                Math.Max(max[0] - min[0], Math.Max(max[1] - min[1], max[2] - min[2])));
            summary.Add(scale.Confirmed ? scale.Note : "Scale not confirmed. " + scale.Note + " The rulers and every measurement will say so until the units are confirmed.");
            notes.Add(scale.Confirmed ? scale.Note : "Scale not confirmed at import. " + scale.Note);

            // ---- Normals.
            if (mesh.Normals == null)
            {
                Say("Working out surface directions");
                MeshOps.ComputeNormals(mesh);
                summary.Add("The file had no surface normals; they were worked out from the scan's own triangles.");
                notes.Add("Normals computed from the triangles (area-weighted); the file had none.");
            }

            // ---- Reduce, only if the scan is too dense to show smoothly.
            if (mesh.TriangleCount > triangleBudget)
            {
                Say($"Reducing {N(mesh.TriangleCount)} triangles for display");
                int[] fewer = services.Reduce(mesh, triangleBudget);
                if (fewer.Length < 3 || fewer.Length % 3 != 0 || fewer.Any(i => i < 0 || i >= mesh.VertexCount))
                    return Fail("The scan is too dense to show as it is, and reducing it did not work.");
                ScanMesh reduced = MeshOps.WithTriangles(mesh, fewer);
                // Normals describe the surface that is drawn. With fewer triangles that surface
                // is a little different, so they are worked out again from the triangles kept;
                // normals left over from the dense scan make the reduced surface look crumpled.
                MeshOps.ComputeNormals(reduced);

                Say("Measuring the reduced surface against the scan");
                (double largest, double median, int checkedPoints, double shareBeyond) = MeshOps.MeasureDeviation(mesh, reduced, tolerance: FineDetailTolerance);
                string F(double mm) => mm.ToString("0.000", CultureInfo.InvariantCulture);
                string measured = shareBeyond > 0
                    ? $"Measured from the scan to the reduced surface ({N(checkedPoints)} points checked), the typical distance is {F(median)} mm; "
                      + $"{(shareBeyond * 100).ToString(shareBeyond < 0.001 ? "0.00" : "0.0", CultureInfo.InvariantCulture)}% of the points are more than "
                      + $"{FineDetailTolerance.ToString("0.0", CultureInfo.InvariantCulture)} mm away, the furthest {F(largest)} mm, so very fine detail is lost in places."
                    : $"Measured from the scan to the reduced surface ({N(checkedPoints)} points checked), the reduced surface lies within {F(largest)} mm (typically {F(median)} mm).";
                summary.Add($"Reduced from {N(sourceTriangles)} to {N(reduced.TriangleCount)} triangles for display. No point was moved. {measured}");
                notes.Add($"Display mesh reduced from the source by removing points only; no point was moved. Normals computed from the reduced triangles. {measured} The full-resolution inspection mesh is not in the pack yet.");
                mesh = reduced;
            }
            else
            {
                summary.Add($"{N(mesh.TriangleCount)} triangles, kept as they are.");
                notes.Add("Display mesh is the source geometry, unchanged.");
            }

            // ---- Colour.
            PreparedTexture? texture = null;
            string texturePath = request.TextureFile.Length > 0 ? request.TextureFile : mesh.TexturePath;
            if (texturePath.Length > 0 && mesh.Uvs == null)
            {
                summary.Add("A colour image was given, but the scan file does not say where the image goes on the surface, so it was not used.");
                texturePath = "";
            }
            if (texturePath.Length > 0)
            {
                Say("Reading the colour image");
                texture = services.PrepareTexture(texturePath, MaxTextureSide);
                summary.Add($"Colour image: {texture.Width} x {texture.Height}. {texture.Note}".Trim());
                notes.Add($"Colour texture from {Path.GetFileName(texturePath)}. {texture.Note}".Trim());
            }
            else if (mesh.Colors != null)
            {
                summary.Add("Colour: stored per point in the scan file.");
                notes.Add("Colour is per point, as stored in the scan file.");
            }
            else
            {
                summary.Add("The scan has no colour. It is shown in a plain neutral tone.");
            }

            // ---- Write the pack file and the record.
            Say("Writing the pack file");
            Directory.CreateDirectory(folder);
            GlbWriter.Write(Path.Combine(folder, "display.glb"), mesh, id, texture?.Bytes, texture?.MimeType ?? "");

            string resolution = sourceTriangles == mesh.TriangleCount
                ? $"{N(mesh.TriangleCount)} triangles"
                : $"source mesh {N(sourceTriangles)} triangles; display mesh {N(mesh.TriangleCount)} triangles";
            resolution += texture != null ? $"; {texture.Width} x {texture.Height} colour texture"
                : mesh.Colors != null ? "; colour per point" : "; no colour";

            // The scale goes into the model's settings, which travel with it. Settings already there (a scan brought in again) keep everything else.
            string settingsPath = Path.Combine(folder, ModelSettingsStore.FileName);
            ModelSettings settings = ModelSettingsStore.Load(settingsPath, out _);
            settings.Scale = scale;
            ModelSettingsStore.Save(settingsPath, settings);

            Say("Adding the record");
            SpecimenStore.Append(target, ImportRules.ToSpecimen(request, id, meshRelative, resolution, notes));

            if (own)
            {
                // A person's own store is a list and its files; read the list back before calling it done.
                if (SpecimenStore.Read(target).All(s => s.Id != id))
                {
                    Undo(recordsPath, recordsBefore, folder, folderExisted);
                    return Fail("The scan did not read back correctly, so it was not kept.");
                }
                return new ImportOutcome { Ok = true, SpecimenId = id, BoneId = request.BoneId, Summary = summary };
            }

            // ---- Read the pack back, as the app will, before calling it done.
            LoadResult after = PackLoader.Load(packDirectory);
            if (after.Pack == null || after.HasErrors || after.Pack.Specimens.All(s => s.Id != id))
            {
                string why = string.Join(" ", after.Issues.Where(i => i.Severity == IssueSeverity.Error).Select(i => i.Message));
                Undo(recordsPath, recordsBefore, folder, folderExisted);
                return Fail("The pack did not read back correctly after the import, so the import was undone. " + why);
            }

            if (!keptInProject)
                summary.Add("The original file is outside the project folder. Keep a copy under downloads, with its credits, so the original stays with the project.");
            return new ImportOutcome { Ok = true, SpecimenId = id, BoneId = request.BoneId, Summary = summary };
        }
        catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException
            or UnauthorizedAccessException or OutOfMemoryException or FormatException or OverflowException)
        {
            Undo(recordsPath, recordsBefore, folder, folderExisted);
            return Fail(e is OutOfMemoryException ? "The scan is too large for this computer's memory." : e.Message);
        }
    }

    private static void Undo(string recordsPath, string? recordsBefore, string folder, bool folderExisted)
    {
        try
        {
            if (recordsBefore != null && File.Exists(recordsPath) && File.ReadAllText(recordsPath) != recordsBefore)
                File.WriteAllText(recordsPath, recordsBefore);
            else if (recordsBefore == null && File.Exists(recordsPath))
                File.Delete(recordsPath);
            if (!folderExisted && Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Nothing more can be done here; the caller still reports the original failure.
        }
    }

    /// <summary>A path inside the project is recorded relative to it, so records do not carry one computer's folder names.</summary>
    private static string DescribePath(string file, string packDirectory)
    {
        try
        {
            string project = Path.GetFullPath(Path.Combine(packDirectory, "..", ".."));
            string full = Path.GetFullPath(file);
            string relative = Path.GetRelativePath(project, full);
            if (!relative.StartsWith("..") && !Path.IsPathRooted(relative)) return relative.Replace('\\', '/');
        }
        catch (ArgumentException)
        {
        }
        return Path.GetFileName(file);
    }
}
