// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace Bones.Core;

/// <summary>
/// What a person has made their own of one scan: their rating, the colour
/// codes they put on it, and the text they wrote over the collection's
/// (the scan's title, details and note; the bone's name and note). Kept on
/// their computer only. It goes into a copy of the model a person saves for
/// themselves, apart from the rest, and never into a model file that ships
/// with the collection.
/// </summary>
public sealed class PersonalRecord
{
    public int Rating { get; init; }
    public List<ColourMark> Codes { get; init; } = new();
    public string Title { get; init; } = "";
    public string Details { get; init; } = "";
    public string Note { get; init; } = "";
    public string BoneName { get; init; } = "";
    public string BoneNote { get; init; } = "";
    /// <summary>The person's own facts about the bone and its landmarks (Stage 10), each saying whether they are asked about it.</summary>
    public List<Fact> Facts { get; init; } = new();

    /// <summary>The sentence written with it, saying what it is.</summary>
    public const string About = "The person's own marks and notes on this scan, kept on their computer. They are not part of the collection.";

    public bool IsEmpty => Rating == 0 && Codes.Count == 0 && Title.Length == 0 && Details.Length == 0 && Note.Length == 0 && BoneName.Length == 0 && BoneNote.Length == 0 && Facts.Count == 0;

    /// <summary>What a person has made their own of a scan, from their marks, their edits and their own facts about its bone. Empty pieces are left out.</summary>
    public static PersonalRecord Of(string scanId, string boneId, ScanMarks? marks, PersonalEdits? edits, IEnumerable<Fact>? facts = null)
    {
        string Edit(EditSubject subject, string id, string field) => edits?.EditOf(subject, id, field)?.Text.Trim() ?? "";
        return new PersonalRecord
        {
            Rating = marks?.RatingOf(scanId) ?? 0,
            Codes = marks?.CodesOn(scanId).Select(c => new ColourMark(c.Name, c.Colour)).ToList() ?? new List<ColourMark>(),
            Title = Edit(EditSubject.Scan, scanId, PersonalEdits.Title),
            Details = Edit(EditSubject.Scan, scanId, PersonalEdits.Details),
            Note = Edit(EditSubject.Scan, scanId, PersonalEdits.Note),
            BoneName = Edit(EditSubject.Bone, boneId, PersonalEdits.Name),
            BoneNote = Edit(EditSubject.Bone, boneId, PersonalEdits.Note),
            Facts = facts?.Select(f => f.Copy()).ToList() ?? new List<Fact>(),
        };
    }

    public JsonObject ToJson()
    {
        JsonObject data = new() { ["about"] = About };
        if (Rating > 0) data["rating"] = Rating;
        if (Codes.Count > 0) data["colour_codes"] = new JsonArray(Codes.Select(c => (JsonNode)new JsonObject { ["name"] = c.Name, ["colour"] = c.Colour }).ToArray());
        if (Title.Length > 0) data["title"] = Title;
        if (Details.Length > 0) data["details"] = Details;
        if (Note.Length > 0) data["note"] = Note;
        if (BoneName.Length > 0) data["bone_name"] = BoneName;
        if (BoneNote.Length > 0) data["bone_note"] = BoneNote;
        if (Facts.Count > 0) data["facts"] = new JsonArray(Facts.Select(f => (JsonNode)f.ToJson(own: true)).ToArray());
        return data;
    }
}

/// <summary>
/// Everything Bones knows about one scan, beyond its features: the bone and
/// its side and how the side was settled, what kind of specimen it is,
/// where it came from with its credit line and licence, anything awaiting
/// review, which way it sits and what its six views are called, and its
/// units and whether they are confirmed. Written into the model file with
/// the features (D-090), so that the file Bones keeps for other programs
/// and the copy a person saves carry the same.
/// </summary>
public sealed class ModelRecord
{
    public string ScanId { get; init; } = "";
    public string BoneId { get; init; } = "";
    /// <summary>The bone's standard name with its side, whatever the person calls it.</summary>
    public string BoneName { get; init; } = "";
    public string Latin { get; init; } = "";
    public Side Side { get; init; } = Side.Midline;
    public BoneKind BoneKind { get; init; } = BoneKind.Bone;
    public string SideBasis { get; init; } = "";
    public SpecimenKind Kind { get; init; } = SpecimenKind.Reference;
    public string Age { get; init; } = "";
    public string Condition { get; init; } = "";
    public string Individual { get; init; } = "";
    /// <summary>True for one of the person's own scans: not part of the collection, no licence checked.</summary>
    public bool OwnScan { get; init; }
    public PackInfo? Pack { get; init; }
    public Provenance Provenance { get; init; } = new();
    public string Review { get; init; } = "";
    /// <summary>The settings whose views are in force (orientation, names of the views).</summary>
    public ModelSettings Views { get; init; } = new();
    /// <summary>True when the views in force are the person's own, not the collection's.</summary>
    public bool OwnViews { get; init; }
    public ModelScale Scale { get; init; } = new();
    /// <summary>The person's own marks and notes: only in a copy they save, never in a file that ships.</summary>
    public PersonalRecord? Personal { get; init; }

    /// <summary>What to multiply a size measured on the stored model by to get true millimetres (1 unless the units were corrected after import).</summary>
    public double Factor
    {
        get
        {
            double factor = Scale.Factor;
            return factor > 0 && double.IsFinite(factor) ? factor : 1.0;
        }
    }

    /// <summary>The record of a scan, from the collection's records and the settings in force.</summary>
    public static ModelRecord Of(ContentPack pack, Specimen specimen, ModelSettings product, ModelSettings? views = null, bool ownViews = false, PersonalRecord? personal = null)
    {
        Bone? bone = pack.BoneById(specimen.Bone);
        bool own = pack.IsOwn(specimen);
        return new ModelRecord
        {
            ScanId = specimen.Id,
            BoneId = specimen.Bone,
            BoneName = bone != null ? pack.StandardDisplayName(bone) : specimen.Bone,
            Latin = bone?.Latin ?? "",
            Side = bone?.Side ?? Side.Midline,
            BoneKind = bone?.Kind ?? BoneKind.Bone,
            SideBasis = product.SideBasis,
            Kind = specimen.Kind,
            Age = specimen.Age,
            Condition = specimen.Condition,
            Individual = specimen.Individual,
            OwnScan = own,
            Pack = own ? null : pack.Info,
            Provenance = specimen.Provenance,
            Review = specimen.Review,
            Views = views ?? product,
            OwnViews = ownViews,
            Scale = product.Scale,
            Personal = personal is { IsEmpty: false } ? personal : null,
        };
    }

    private static string Lower(Enum value) => value.ToString().ToLowerInvariant();

    private static JsonArray Vector(double[] v) => new(v.Select(x => (JsonNode)Math.Round(x, 6)).ToArray());

    /// <summary>The record as written into the model file. Pieces with nothing in them are left out.</summary>
    public JsonObject ToJson(int features = 0, int hidden = 0)
    {
        JsonObject data = new() { ["scan"] = ScanId, ["bone"] = BoneName, ["bone_id"] = BoneId };
        void Put(JsonObject into, string key, string value)
        {
            if (!string.IsNullOrWhiteSpace(value)) into[key] = value.Trim();
        }
        Put(data, "latin", Latin);
        data["side"] = BoneKind == BoneKind.Tooth && Side == Side.Midline ? "not applicable" : Lower(Side);
        Put(data, "side_settled", SideBasis);
        data["kind_of_bone"] = Lower(BoneKind);
        data["specimen"] = Lower(Kind);
        Put(data, "age", Age);
        Put(data, "condition", Condition);
        Put(data, "individual", Individual);
        if (OwnScan) data["own_scan"] = "One of the person's own scans: not part of the collection, and no licence was checked for it.";
        else if (Pack != null)
        {
            JsonObject collection = new();
            Put(collection, "id", Pack.Id);
            Put(collection, "title", Pack.Title);
            Put(collection, "version", Pack.Version);
            if (collection.Count > 0) data["collection"] = collection;
        }

        JsonObject source = new();
        Put(source, "source", Provenance.Source);
        Put(source, "page", Provenance.PageUrl);
        Put(source, "credit", Provenance.Attribution);
        Put(source, "licence", Provenance.Licence);
        Put(source, "licence_text", SourceList.LicenceAddress(Provenance.Licence));
        Put(source, "method", Provenance.Method);
        Put(source, "resolution", Provenance.Resolution);
        Put(source, "units_stated", Provenance.Units);
        Put(source, "downloaded", Provenance.Downloaded);
        if (Provenance.Repairs.Count(r => !string.IsNullOrWhiteSpace(r)) > 0)
            source["changes_made"] = new JsonArray(Provenance.Repairs.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => (JsonNode)r.Trim()).ToArray());
        Put(source, "notes", Provenance.Notes);
        if (source.Count > 0) data["source"] = source;
        Put(data, "awaiting_review", Review);

        // Which way it sits, and the names of its six views.
        JsonObject views = new() { ["set_up"] = Views.IsOriented };
        if (OwnViews) views["own"] = true;
        Put(views, "names_from", Views.TermSet);
        JsonObject names = new();
        foreach (BodyDirection direction in Enum.GetValues<BodyDirection>()) Put(names, Lower(direction), Views.Labels.Of(direction));
        views["names"] = names;
        if (Views.Orientation is { } o)
        {
            // Unit directions in the model's own coordinates.
            views["toward_right"] = Vector(o.Right);
            views["toward_anterior"] = Vector(o.Anterior);
            views["toward_superior"] = Vector(o.Superior);
        }
        data["views"] = views;

        // The model's units: its coordinates are stored in millimetres, as true as the units its file was taken to be in.
        JsonObject scale = new()
        {
            ["coordinates"] = "millimetres",
            ["confirmed"] = Scale.Confirmed,
        };
        if (Scale.Confirmed) scale["confirmed_by"] = Scale.ConfirmedBy == ModelScale.ByFile ? "the file" : "a person";
        Put(scale, "file_units", Scale.Units);
        Put(scale, "imported_as", Scale.ImportedAs);
        Put(scale, "note", Scale.Note);
        if (Math.Abs(Factor - 1) > 1e-12)
        {
            scale["factor"] = Math.Round(Factor, 9);
            scale["factor_note"] = "The file's units were corrected after it was brought in: multiply a position by the factor for true millimetres. The features' figures are already in true millimetres.";
        }
        data["scale"] = scale;

        data["features"] = features;
        if (hidden > 0) data["hidden_features"] = hidden;
        return data;
    }
}
