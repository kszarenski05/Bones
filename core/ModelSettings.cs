// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bones.Core;

/// <summary>The six directions of a model once it has been set in anatomical position.</summary>
public enum BodyDirection { Anterior, Posterior, Superior, Inferior, Right, Left }

/// <summary>
/// Point, Line and Area mark features. Brush is surface painted by hand.
/// Distance is a run of points measured in straight lines; Polygon is a
/// closed run of points whose area is measured.
/// </summary>
public enum AnnotationKind { Point, Line, Area, Brush, Distance, Polygon, Section, Angle, Board, Fit, Height }

/// <summary>
/// A named feature marked on a model's surface: a single point, a line from
/// a start to a stop that follows the surface, or an area around a centre.
/// Positions are in the model's own coordinates (millimetres).
/// </summary>
public sealed class Annotation
{
    public string Id { get; set; } = "";
    public AnnotationKind Kind { get; set; } = AnnotationKind.Point;
    public string Name { get; set; } = "";
    public string Note { get; set; } = "";
    /// <summary>Colour as "#rrggbb".</summary>
    public string Colour { get; set; } = "#ffd23f";
    /// <summary>The point; the start of a line; the centre of an area.</summary>
    public double[] Start { get; set; } = { 0, 0, 0 };
    /// <summary>The stop of a line; a point on the edge of an area. Empty for a point.</summary>
    public double[] Stop { get; set; } = Array.Empty<double>();
    /// <summary>The surface direction at the start, pointing away from the bone.</summary>
    public double[] Normal { get; set; } = { 0, 0, 1 };
    /// <summary>
    /// For a line: the points it passes through on the surface, start to stop.
    /// For a distance or a polygon: the points picked, in order, joined by straight lines.
    /// </summary>
    public List<double[]> Path { get; set; } = new();
    /// <summary>Where the name hovers, in the model's coordinates. Empty: a little way off the surface.</summary>
    public double[] Label { get; set; } = Array.Empty<double>();
    /// <summary>For a brush, or a shape fitted to paint: the painted surface points, as runs (first point, how many, first point, how many…).</summary>
    public List<int> Painted { get; set; } = new();
    /// <summary>For a brush, or a shape fitted to paint: how many surface points the scan had when it was painted. Paint on a changed scan is not drawn.</summary>
    public int PaintedOf { get; set; }
    /// <summary>For an area: how far it reaches from the centre, measured along the surface.</summary>
    public double Radius { get; set; }
    /// <summary>Whether study sessions may ask about this feature.</summary>
    public bool Study { get; set; } = true;
    /// <summary>Shown or hidden in the viewer.</summary>
    public bool Shown { get; set; } = true;
    /// <summary>For a measurement: whether its figures (lengths, area) are written on the model and in the list.</summary>
    public bool Figures { get; set; } = true;
    /// <summary>
    /// For a section kept as a feature: the plane, as one word
    /// (<see cref="SectionPlane.ToWord"/>). Its outline and figures are not
    /// kept: they are worked out from the scan each time, so they are
    /// always the scan's own. <see cref="Start"/> is the middle of the
    /// outline when it was kept, where the name hovers.
    /// </summary>
    public string Section { get; set; } = "";
    /// <summary>
    /// For a board measurement: how its direction was chosen and the
    /// direction, as one word (<see cref="BoardMeasure.Word"/>). Its two
    /// points (<see cref="Path"/>) are where the plates touch the scan. Not
    /// written for other kinds.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Board { get; set; }
    /// <summary>
    /// For a fitted shape: which shape (<see cref="FitMeasure.Shapes"/>). The
    /// shape itself is fitted each time to the spots picked (<see cref="Path"/>),
    /// or, with no spots, to the surface points of the paint it keeps
    /// (<see cref="Painted"/>, <see cref="PaintedOf"/>, as a brush keeps them).
    /// Not written for other kinds.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Fit { get; set; }
    /// <summary>
    /// For a height: how what it is measured from was given
    /// (<see cref="HeightMeasure.Ways"/>): a plane through the first three
    /// points of <see cref="Path"/>, a line through the first two, or a plane
    /// taken from another feature and kept as three points on it. The last
    /// point is the one measured. Not written for other kinds.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Height { get; set; }
}

/// <summary>The names of the six directions for one model, as shown on its view buttons.</summary>
public sealed class DirectionLabels
{
    public string Anterior { get; set; } = "Anterior";
    public string Posterior { get; set; } = "Posterior";
    public string Superior { get; set; } = "Superior";
    public string Inferior { get; set; } = "Inferior";
    public string Right { get; set; } = "Right";
    public string Left { get; set; } = "Left";

    public string Of(BodyDirection direction) => direction switch
    {
        BodyDirection.Anterior => Anterior,
        BodyDirection.Posterior => Posterior,
        BodyDirection.Superior => Superior,
        BodyDirection.Inferior => Inferior,
        BodyDirection.Right => Right,
        _ => Left,
    };

    public void Set(BodyDirection direction, string name)
    {
        switch (direction)
        {
            case BodyDirection.Anterior: Anterior = name; break;
            case BodyDirection.Posterior: Posterior = name; break;
            case BodyDirection.Superior: Superior = name; break;
            case BodyDirection.Inferior: Inferior = name; break;
            case BodyDirection.Right: Right = name; break;
            default: Left = name; break;
        }
    }
}

/// <summary>Which way a model sits: three directions of the body, as unit vectors in the model's own coordinates.</summary>
public sealed class ModelOrientation
{
    /// <summary>Toward the body's right.</summary>
    public double[] Right { get; set; } = { 1, 0, 0 };
    public double[] Anterior { get; set; } = { 0, 1, 0 };
    public double[] Superior { get; set; } = { 0, 0, 1 };
}

/// <summary>
/// Everything set up for one model beyond the scan itself: which way it
/// sits, what its six views are called, how its side was settled, and the
/// features marked on it. Saved beside the scan as model.json, so it ships
/// with the pack.
/// </summary>
public sealed class ModelSettings
{
    public int Schema { get; set; } = 1;
    /// <summary>Null until the model has been set in anatomical position.</summary>
    public ModelOrientation? Orientation { get; set; }
    /// <summary>The family of names the labels were taken from: general, limb, hand, foot or tooth.</summary>
    public string TermSet { get; set; } = "";
    public DirectionLabels Labels { get; set; } = new();
    /// <summary>How the side of the body was settled; see <see cref="SideBasis"/>.</summary>
    public string SideBasis { get; set; } = "";
    public List<Annotation> Annotations { get; set; } = new();
    /// <summary>What is known of the model's scale: the units its file was taken to be in, and whether that has been confirmed.</summary>
    public ModelScale Scale { get; set; } = new();
    /// <summary>
    /// The landmark checklist's "not on this scan": the ids of the names
    /// catalogue's landmarks that this specimen does not show (broken,
    /// hidden, not formed). Null, and not written, while there are none.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? NotOnScan { get; set; }

    [JsonIgnore] public bool IsOriented => Orientation != null;
}

/// <summary>
/// What is known of a model's scale. A scan is stored in millimetres, but
/// that is only as true as the units its file was taken to be in when it
/// came in, and most scan files do not say. Until the file itself or a
/// person settles the units, every size read off the model is unconfirmed.
/// A model with no record of this (one imported before it was kept) is
/// unconfirmed, taken as millimetres.
/// </summary>
public sealed class ModelScale
{
    public const string ByFile = "file";
    public const string ByPerson = "person";

    /// <summary>Who settled the units: "file" when the file states them, "person" when someone checked; empty while nobody has.</summary>
    public string ConfirmedBy { get; set; } = "";
    /// <summary>The units the file's numbers are now held to be in: mm, cm, m or in.</summary>
    public string Units { get; set; } = "mm";
    /// <summary>The units the file's numbers were taken to be in when the scan was brought in and converted to millimetres. Never changes.</summary>
    public string ImportedAs { get; set; } = "mm";
    /// <summary>Where the units come from, or why they are not confirmed, in a sentence.</summary>
    public string Note { get; set; } = "";

    [JsonIgnore] public bool Confirmed => ConfirmedBy is ByFile or ByPerson;

    /// <summary>
    /// What to multiply a length measured on the stored model by to get
    /// true millimetres: 1 unless the units were corrected after import.
    /// (Brought in as millimetres and later found to be centimetres: 10.)
    /// </summary>
    [JsonIgnore]
    public double Factor
    {
        get
        {
            double now = Import.ImportRules.MillimetresPer(Units), then = Import.ImportRules.MillimetresPer(ImportedAs);
            return now > 0 && then > 0 ? now / then : 1.0;
        }
    }

    public ModelScale Copy() => new() { ConfirmedBy = ConfirmedBy, Units = Units, ImportedAs = ImportedAs, Note = Note };

    /// <summary>The longest side a single human bone, or a few joined, can believably have, in millimetres; and the shortest.</summary>
    public const double LongestBelievable = 2500, ShortestBelievable = 1;

    /// <summary>Is a size, in millimetres, one a scan of bone could have? Used to doubt a file whose stated units give a bone the size of a house or a grain of sand.</summary>
    public static bool Believable(double longestSideMillimetres) =>
        longestSideMillimetres >= ShortestBelievable && longestSideMillimetres <= LongestBelievable;

    /// <summary>
    /// Settle a new scan's scale as it comes in: from what its file states,
    /// the units it is being imported as, whether a person has checked
    /// them, and the size those units give it.
    /// </summary>
    public static ModelScale AtImport(Import.StatedUnits stated, string importedAs, bool checkedByPerson, double longestSideMillimetres)
    {
        string units = Import.UnitsInFile.ShortName(importedAs);
        if (units.Length == 0) units = "mm";
        string word = Import.UnitsInFile.Word(units);
        string size = longestSideMillimetres.ToString(longestSideMillimetres >= 10 ? "0" : "0.0", System.Globalization.CultureInfo.InvariantCulture) + " mm";
        ModelScale scale = new() { Units = units, ImportedAs = units };
        if (stated.Known && stated.Units == units && Believable(longestSideMillimetres))
        {
            scale.ConfirmedBy = ByFile;
            scale.Note = $"Units from the file: {stated.Where}.";
        }
        else if (checkedByPerson)
        {
            scale.ConfirmedBy = ByPerson;
            scale.Note = $"Units ({word}) checked by the person who brought the scan in.";
        }
        else if (!stated.Known)
            scale.Note = $"The file does not say which units it uses. It was brought in as {word}, which makes its longest side {size}.";
        else if (stated.Units != units)
            scale.Note = $"The file states {Import.UnitsInFile.Word(stated.Units)} ({stated.Where}), but it was brought in as {word}, which makes its longest side {size}.";
        else
            scale.Note = $"The file states {word} ({stated.Where}), but that makes its longest side {size}, which is not a size a bone has. Its units need checking.";
        return scale;
    }
}

/// <summary>The ways a model's side of the body can have been settled.</summary>
public static class SideBasis
{
    public const string NotApplicable = "not applicable";
    public const string StatedBySource = "stated by the source";
    public const string ReadFromScan = "read from the scan, not confirmed";
    public const string Confirmed = "confirmed by an anatomist";
    public static readonly string[] All = { StatedBySource, ReadFromScan, Confirmed };

    /// <summary>True when the side can be relied on in study sessions.</summary>
    public static bool IsReliable(string basis) => basis is StatedBySource or Confirmed or NotApplicable;
}

public static class ModelSettingsStore
{
    public const string FileName = "model.json";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>Where a scan's settings live in its pack: beside its mesh file.</summary>
    public static string PathFor(string packDirectory, Specimen specimen)
    {
        string mesh = specimen.Meshes.Display.Length > 0 ? specimen.Meshes.Display : specimen.Meshes.Inspect;
        string folder = mesh.Length > 0 ? Path.GetDirectoryName(Path.Combine(packDirectory, mesh)) ?? packDirectory
            : Path.Combine(packDirectory, "specimens", specimen.Id);
        return Path.Combine(folder, FileName);
    }

    /// <summary>Read settings. A missing file gives empty settings; a damaged one is reported.</summary>
    public static ModelSettings Load(string path, out string problem)
    {
        problem = "";
        if (!File.Exists(path)) return new ModelSettings();
        try
        {
            ModelSettings settings = JsonSerializer.Deserialize<ModelSettings>(File.ReadAllText(path), Options) ?? new ModelSettings();
            List<string> problems = Problems(settings);
            if (problems.Count > 0)
            {
                problem = string.Join(" ", problems);
                // Keep what is sound; drop what cannot be shown.
                if (settings.Orientation != null && !IsFrame(settings.Orientation)) settings.Orientation = null;
                settings.Annotations.RemoveAll(a => !IsUsable(a));
            }
            return settings;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            problem = "The model's settings file could not be read: " + e.Message;
            return new ModelSettings();
        }
    }

    public static void Save(string path, ModelSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string json = JsonSerializer.Serialize(settings, Options).Replace("\r\n", "\n") + "\n";
        string temporary = path + ".writing";
        File.WriteAllText(temporary, json);
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>The settings as text, for keeping a copy of how things stood.</summary>
    public static string ToText(ModelSettings settings) => JsonSerializer.Serialize(settings, Options);

    /// <summary>Settings from text made by <see cref="ToText"/>.</summary>
    public static ModelSettings FromText(string text) => JsonSerializer.Deserialize<ModelSettings>(text, Options) ?? new ModelSettings();

    /// <summary>Make one set of settings the same as another, keeping the object and its list of annotations in place.</summary>
    public static void CopyInto(ModelSettings from, ModelSettings into)
    {
        ModelSettings copy = FromText(ToText(from));
        into.Schema = copy.Schema;
        into.Orientation = copy.Orientation;
        into.TermSet = copy.TermSet;
        into.Labels = copy.Labels;
        into.SideBasis = copy.SideBasis;
        into.Scale = copy.Scale;
        into.Annotations.Clear();
        into.Annotations.AddRange(copy.Annotations);
        into.NotOnScan = copy.NotOnScan;
    }

    /// <summary>What is wrong with a set of settings, in plain words. Empty means sound.</summary>
    public static List<string> Problems(ModelSettings settings)
    {
        List<string> problems = new();
        if (settings.Orientation != null && !IsFrame(settings.Orientation))
            problems.Add("The model's orientation is not three directions at right angles.");
        HashSet<string> ids = new();
        foreach (Annotation annotation in settings.Annotations)
        {
            if (!IsUsable(annotation)) problems.Add($"Annotation '{annotation.Name}' has no usable position.");
            if (annotation.Id.Length == 0 || !ids.Add(annotation.Id)) problems.Add($"Annotation '{annotation.Name}' has a missing or repeated id.");
        }
        return problems;
    }

    private static bool IsVector(double[]? v) => v is { Length: 3 } && v.All(double.IsFinite);

    private static bool IsUsable(Annotation a) =>
        IsVector(a.Start) && a.Path.All(IsVector) && (a.Label.Length == 0 || IsVector(a.Label)) && a.Kind switch
        {
            AnnotationKind.Line or AnnotationKind.Area => IsVector(a.Stop),
            AnnotationKind.Distance => a.Path.Count >= 2,
            AnnotationKind.Polygon => a.Path.Count >= 3,
            AnnotationKind.Angle => a.Path.Count is 3 or 4,
            AnnotationKind.Board => a.Path.Count == 2 && BoardMeasure.FromWord(a.Board) != null,
            // A fit's spots are picked, or are the points of paint it keeps as a brush does.
            AnnotationKind.Fit => a.Fit != null && FitMeasure.Shapes.Contains(a.Fit)
                && (a.Path.Count >= FitMeasure.Fewest(a.Fit) || (a.Path.Count == 0 && a.Painted.Count >= 2 && a.Painted.Count % 2 == 0 && a.Painted.All(n => n >= 0))),
            AnnotationKind.Section => SectionPlane.FromWord(a.Section) != null,
            AnnotationKind.Height => a.Height != null && HeightMeasure.Ways.Contains(a.Height) && a.Path.Count == HeightMeasure.Points(a.Height),
            AnnotationKind.Brush => a.Painted.Count % 2 == 0 && a.Painted.All(n => n >= 0),
            _ => true,
        };

    private static bool IsFrame(ModelOrientation o)
    {
        if (!IsVector(o.Right) || !IsVector(o.Anterior) || !IsVector(o.Superior)) return false;
        double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
        bool unit = Math.Abs(Dot(o.Right, o.Right) - 1) < 1e-3 && Math.Abs(Dot(o.Anterior, o.Anterior) - 1) < 1e-3 && Math.Abs(Dot(o.Superior, o.Superior) - 1) < 1e-3;
        bool square = Math.Abs(Dot(o.Right, o.Anterior)) < 1e-3 && Math.Abs(Dot(o.Right, o.Superior)) < 1e-3 && Math.Abs(Dot(o.Anterior, o.Superior)) < 1e-3;
        // Right x Anterior must be Superior: a real bone, not its mirror image.
        double[] cross = AnatomicalFrame.Cross(o.Right, o.Anterior);
        return unit && square && Dot(cross, o.Superior) > 0.99;
    }

    /// <summary>A new id that no annotation in the list uses yet.</summary>
    public static string NewAnnotationId(IEnumerable<Annotation> existing)
    {
        HashSet<string> taken = new(existing.Select(a => a.Id));
        for (int n = taken.Count + 1; ; n++)
        {
            string id = "a" + n;
            if (!taken.Contains(id)) return id;
        }
    }
}
