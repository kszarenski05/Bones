// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Bones.Core;
using Bones.Core.Study;
using Bones.Ui;
using Bones.View;
using Godot;

namespace Bones;

/// <summary>
/// Your results on the map (page G4-uses, answer 7, D-267): in
/// Your results (See them all…), the whole skeleton coloured by how well each
/// bone is known, from the schedule (D-267's reading b: FSRS's stability and
/// lapses; core <see cref="BoneResults"/>): known well, shaky, weak, not
/// studied yet. A click on a bone shows its questions' history in the table
/// and offers Study it now; Show all puts every row back. The same colours
/// are a Colour ▾ choice on the map in the view. The figure is a map, not bone.
/// </summary>
public partial class Main
{
    private SkeletonFigure? _resultsFigure;
    private Control? _resultsMapColumn;
    private RichTextLabel? _resultsLegend;
    private Label? _resultsMapName, _resultsBoneWords;
    private HBoxContainer? _resultsBoneRow;
    private Button? _resultsStudyNow, _resultsShowAll;
    private Dictionary<string, BoneStanding> _resultsStandings = new();
    /// <summary>The bone chosen on Your results' map: the table shows its history alone. Empty: every row.</summary>
    private string _resultsBone = "";
    private HashSet<string>? _resultsBoneKeys;

    /// <summary>Your results' map, at the window's left: the figure, its legend, the bone pointed at.</summary>
    private Control BuildResultsMap()
    {
        VBoxContainer column = new() { Name = "ResultsMap", CustomMinimumSize = new Vector2(Look.Px(230), 0f) };
        column.AddThemeConstantOverride("separation", 6);
        _resultsMapColumn = column;
        _resultsFigure = AddFigure(new SkeletonFigure
        {
            Name = "ResultsFigure",
            CustomMinimumSize = new Vector2(Look.Px(230), Look.Px(330)),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            TooltipText = Bones.Ui.Tips.Text("How well you know each bone, on the whole skeleton (a map, not bone), from your answers so far and the schedule. Click a bone: its questions' history in the table, and Study it now. The wheel zooms about the pointer, a drag turns it"),
        });
        _resultsFigure.ColourOf = ResultsMapColour;
        _resultsFigure.Clicked += ChooseResultsBone;
        _resultsFigure.Pointed += bone =>
        {
            if (_resultsMapName == null) return;
            _resultsMapName.Text = bone.Length > 0 && _pack?.BoneById(bone) is { } pointed
                ? $"{MapBoneName(pointed)} · {BoneResults.Words(_resultsStandings.GetValueOrDefault(bone)).ToLowerInvariant()}"
                : ResultsMapHint;
        };
        column.AddChild(_resultsFigure);
        _resultsMapName = new Label { Name = "ResultsMapName", Text = ResultsMapHint, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        Look.FontSize(_resultsMapName, 12);
        _resultsMapName.AddThemeColorOverride("font_color", Look.Quiet);
        column.AddChild(_resultsMapName);
        _resultsLegend = new RichTextLabel
        {
            Name = "ResultsLegend", BbcodeEnabled = true, FitContent = true, ScrollActive = false, AutowrapMode = TextServer.AutowrapMode.Off,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        Look.FontSize(_resultsLegend, 13, "normal_font_size");
        column.AddChild(_resultsLegend);
        Label how = new()
        {
            Name = "ResultsHow", AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = Control.MouseFilterEnum.Stop,
            Text = "From your answers so far (the study log and the schedule).",
            TooltipText = Bones.Ui.Tips.Text($"Known well: everything asked about the bone is held for {BoneResults.KnownWellDays:0} days or more. Weak: something about it was just missed, or forgotten {BoneResults.WeakLapses} times or more and not yet held for {BoneResults.KnownWellDays:0} days. Shaky: the rest of what has been asked. Left and right share their results"),
        };
        Look.FontSize(how, 12);
        how.AddThemeColorOverride("font_color", Look.Dim);
        column.AddChild(how);
        return column;
    }

    private const string ResultsMapHint = "Point at a bone to name it; click it for its history.";

    /// <summary>The line over the table while a bone is chosen: its name and standing, Study it now, Show all.</summary>
    private Control BuildResultsBoneRow()
    {
        _resultsBoneRow = new HBoxContainer { Name = "ResultsBone", Visible = false };
        _resultsBoneRow.AddThemeConstantOverride("separation", 10);
        _resultsBoneWords = new Label { Name = "Words", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, VerticalAlignment = VerticalAlignment.Center, ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
        Look.FontSize(_resultsBoneWords, 14);
        Look.MakeStrong(_resultsBoneWords);
        _resultsBoneRow.AddChild(_resultsBoneWords);
        _resultsStudyNow = new Button { Name = "StudyNow", Text = "Study it now", FocusMode = Control.FocusModeEnum.None,
            TooltipText = Bones.Ui.Tips.Text("Start a session on this bone, both its sides, with the choices Bones starts with") };
        Look.FontSize(_resultsStudyNow, 14);
        _resultsStudyNow.Pressed += StudyResultsBoneNow;
        _resultsBoneRow.AddChild(_resultsStudyNow);
        _resultsShowAll = new Button { Name = "ShowAll", Text = "Show all", FocusMode = Control.FocusModeEnum.None,
            TooltipText = Bones.Ui.Tips.Text("Every thing you have been asked again, not this bone's alone") };
        Look.FontSize(_resultsShowAll, 14);
        _resultsShowAll.Pressed += () => ChooseResultsBone("");
        _resultsBoneRow.AddChild(_resultsShowAll);
        return _resultsBoneRow;
    }

    /// <summary>Colour the map and fill its legend from the results as they stand.</summary>
    private void FillResultsMap()
    {
        if (_pack is not { } pack || _resultsFigure == null) return;
        bool map = pack.Skeleton != null;
        if (_resultsMapColumn != null) _resultsMapColumn.Visible = map;
        _resultsStandings = BoneResults.Standings(pack, _studyProgress);
        if (_resultsBone.Length > 0 && pack.BoneById(_resultsBone) == null) _resultsBone = "";
        _resultsBoneKeys = _resultsBone.Length > 0 ? BoneResults.KeysOf(pack, _studyProgress, _resultsBone).ToHashSet() : null;
        if (_resultsLegend != null) _resultsLegend.Text = _resultsOnMixUps ? MixUpsLegendText : ResultsLegendText(_resultsStandings, withMissing: false);
        if (map) _resultsFigure.Recolour();
        ShowResultsBone();
    }

    /// <summary>The legend of Your results' colours, with how many bones and teeth stand at each.</summary>
    private static string ResultsLegendText(IReadOnlyDictionary<string, BoneStanding> standings, bool withMissing, int missing = 0)
    {
        Dictionary<BoneStanding, int> counts = BoneResults.Counts(standings);
        string Line(BoneStanding s) => $"[color=#{SkeletonLook.Of(s).ToHtml(false)}]■[/color] {BoneResults.Words(s)}   {counts[s].ToString(CultureInfo.InvariantCulture)}";
        string text = string.Join("\n", new[] { BoneStanding.KnownWell, BoneStanding.Shaky, BoneStanding.Weak, BoneStanding.NotStudied }.Select(Line));
        return withMissing ? text + $"\n[color=#{Look.Hint.ToHtml(false)}]◌[/color] Not in the map   {missing.ToString(CultureInfo.InvariantCulture)}" : text;
    }

    private Color ResultsMapColour(string bone)
    {
        if (_resultsOnMixUps) return MixUpsMapColour(bone);
        if (bone == _resultsBone) return SkeletonLook.Teal;
        if (_resultsFigure != null && bone == _resultsFigure.Hover) return SkeletonLook.HoverTint;
        return SkeletonLook.Of(_resultsStandings.GetValueOrDefault(bone));
    }

    /// <summary>Choose a bone on Your results' map: the table shows its questions' history alone, with Study it now. Empty: every row again.</summary>
    private void ChooseResultsBone(string bone)
    {
        if (_resultsOnMixUps)
        {
            ChooseMixUpsBone(bone);
            return;
        }
        string was = _resultsBone;
        _resultsBone = bone == was ? "" : bone;
        _resultsBoneKeys = _resultsBone.Length > 0 && _pack != null ? BoneResults.KeysOf(_pack, _studyProgress, _resultsBone).ToHashSet() : null;
        _resultsFigure?.Recolour(was, _resultsBone);
        ShowResultsBone();
        ShowStudyResultRows();
    }

    private void ShowResultsBone()
    {
        if (_resultsBoneRow == null || _resultsBoneWords == null || _resultsStudyNow == null) return;
        Bone? bone = _resultsBone.Length > 0 ? _pack?.BoneById(_resultsBone) : null;
        _resultsBoneRow.Visible = bone != null;
        if (bone == null || _pack == null) return;
        int things = _resultsBoneKeys?.Count ?? 0;
        string name = _pack.BoneName(bone);
        bool alone = bone.Side == Bones.Core.Side.Midline || bone.Kind == BoneKind.Tooth;
        _resultsBoneWords.Text = $"{name}{(alone ? "" : ", left and right")} · {BoneResults.Words(_resultsStandings.GetValueOrDefault(bone.Id))}"
            + $" · {(things == 0 ? "nothing asked yet" : things == 1 ? "1 thing asked" : $"{things} things asked")}";
        bool there = _pack.Bones.Where(b => StudyKeys.BoneOf(b) == StudyKeys.BoneOf(bone)).Any(b => SkeletonMap.HasModel(SkeletonMap.LookOf(_pack, b.Id, s => _marks.IsIgnored(s.Id))));
        _resultsStudyNow.Disabled = !there || StudySessionOn;
        _resultsStudyNow.TooltipText = Bones.Ui.Tips.Text(there ? $"Start a session on {StudyNames.WithThe(name)}{(alone ? "" : ", both its sides")}, with the choices Bones starts with"
            : "The collection has no scan or model of this bone yet, so there is nothing to ask about it");
    }

    /// <summary>Study it now: a session on the chosen bone (both its sides), with the choices Bones starts with; Your results steps aside.</summary>
    private void StudyResultsBoneNow()
    {
        if (_pack?.BoneById(_resultsBone) is not { } bone || StudySessionOn) return;
        StudyOptions options = new();
        options.Regions.Add(StudyKeys.BoneOf(bone));
        _resultsWindow?.Hide();
        StartStudySession(options, _pack.BoneName(bone));
    }
}
