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
/// My mix-ups (the study mode's Stage 9, page S6 with answer 4,
/// D-272; L-16): in Your results, a tab beside Everything asked listing
/// which bone the person named for which (you chose, for, how often, when
/// last), the pairs mixed up most first, each with Compare; the pair chosen
/// lit on the whole skeleton (what it was teal, what was chosen amber), a
/// click on a bone keeping its pairs alone; and Study these pairs now, a
/// session of My mix-ups. Kept on this computer with the results, never in
/// the collection; Forget my results… forgets them too.
/// </summary>
public partial class Main
{
    private Button? _resultsTabEverything, _resultsTabMixUps, _mixUpsStudy;
    private VBoxContainer? _resultsEverything, _resultsMixUps;
    private Tree? _mixUpsTree;
    private Label? _mixUpsNone;
    private bool _resultsOnMixUps;
    private List<MixUpRow> _mixUpRows = new();
    /// <summary>The pair chosen in the list (lit on the map), and the bone chosen on the map (its pairs alone), by stems.</summary>
    private (string Chose, string For)? _mixUpChosen;
    private string _mixUpsBone = "";

    private static readonly string[] MixUpColumns = { "You chose", "For", "Times", "Last", "" };
    private const string MixUpsLegendText = "[color=#6FD3C7]■[/color] what it was   [color=#E0A84A]■[/color] what you chose";

    private Control BuildResultsTabs()
    {
        HBoxContainer tabs = new() { Name = "Tabs" };
        tabs.AddThemeConstantOverride("separation", 2);
        Button Tab(string name, string text, string tip, bool mixUps)
        {
            Button tab = new() { Name = name, Text = text, ToggleMode = true, FocusMode = Control.FocusModeEnum.None, TooltipText = Bones.Ui.Tips.Text(tip) };
            Look.FontSize(tab, 14);
            tab.AddThemeStyleboxOverride("normal", Look.Box(Look.Panel, 4, 6, Look.Line));
            tab.AddThemeStyleboxOverride("hover", Look.Box(Look.Hover, 4, 6, Look.Line));
            StyleBoxFlat lit = Look.Box(Look.Chosen, 4, 6, Look.Accent);
            tab.AddThemeStyleboxOverride("pressed", lit);
            tab.AddThemeStyleboxOverride("hover_pressed", lit);
            tab.Pressed += () => ShowResultsTab(mixUps);
            tabs.AddChild(tab);
            return tab;
        }
        _resultsTabEverything = Tab("EverythingAskedTab", "Everything asked", "Each thing you have been asked: how often, how often right, when last, when it is due again", false);
        _resultsTabMixUps = Tab("MixUpsTab", "My mix-ups", "Which bone you named for which, the pairs you mix up most first, each with Compare: kept on this computer, never in the collection", true);
        _resultsTabEverything.ButtonPressed = true;
        return tabs;
    }

    private Control BuildMixUpsPage()
    {
        VBoxContainer page = new() { Name = "MixUps", Visible = false, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        page.AddThemeConstantOverride("separation", 6);
        _resultsMixUps = page;
        Label intro = new()
        {
            Name = "Intro", AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Text = "Each time you named one bone for another: kept on this computer, never in the collection. The pairs you mix up most come first.",
        };
        Look.FontSize(intro, 13);
        intro.AddThemeColorOverride("font_color", Look.Quiet);
        page.AddChild(intro);
        _mixUpsNone = new Label
        {
            Name = "None", Visible = false, AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Text = "No mix-ups yet: a bone named for another in a session that counts results (which bone is this, which bone is this part of, which bone is this slice from) is kept here.",
        };
        Look.FontSize(_mixUpsNone, 14);
        page.AddChild(_mixUpsNone);
        Tree tree = new()
        {
            Name = "MixUpsTable", Columns = MixUpColumns.Length, ColumnTitlesVisible = true, HideRoot = true, SelectMode = Tree.SelectModeEnum.Row, FocusMode = Control.FocusModeEnum.None,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            TooltipText = Bones.Ui.Tips.Text("Each bone you named for another (you chose), what it was (for), how many times and when last. Choose a pair to see it on the map; Compare shows the two side by side"),
        };
        Look.FontSize(tree, 14);
        for (int i = 0; i < MixUpColumns.Length; i++)
        {
            tree.SetColumnTitle(i, MixUpColumns[i]);
            tree.SetColumnTitleAlignment(i, i == 2 ? HorizontalAlignment.Center : HorizontalAlignment.Left);
            tree.SetColumnExpand(i, i < 2);
            tree.SetColumnClipContent(i, true);
            if (i >= 2) tree.SetColumnCustomMinimumWidth(i, Look.Px(i == 2 ? 70 : i == 3 ? 110 : 96));
        }
        tree.ItemSelected += () =>
        {
            if (tree.GetSelected()?.GetMetadata(0).AsString() is { Length: > 0 } key && key.Split('|') is { Length: 2 } pair) ChooseMixUp(pair[0], pair[1]);
        };
        tree.ItemMouseSelected += (at, button) =>
        {
            if (button != (long)MouseButton.Left || tree.GetColumnAtPosition(at) != 4) return;
            if (tree.GetItemAtPosition(at)?.GetMetadata(0).AsString() is { Length: > 0 } key && key.Split('|') is { Length: 2 } pair) CompareMixUp(pair[0], pair[1]);
        };
        page.AddChild(tree);
        _mixUpsTree = tree;
        HBoxContainer study = new() { Name = "StudyPairs" };
        study.AddThemeConstantOverride("separation", 10);
        _mixUpsStudy = new Button { Name = "StudyPairsNow", Text = "Study these pairs now", FocusMode = Control.FocusModeEnum.None,
            TooltipText = Bones.Ui.Tips.Text("A session of My mix-ups: each pair asked back to back, the one you chose and the one it was, the pairs you mix up most first") };
        Look.FontSize(_mixUpsStudy, 14);
        _mixUpsStudy.Pressed += StudyMixUpsNow;
        study.AddChild(_mixUpsStudy);
        Label studyWords = new() { Name = "Words", Text = "a session of My mix-ups: each pair asked back to back", VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
        Look.FontSize(studyWords, 13);
        studyWords.AddThemeColorOverride("font_color", Look.Quiet);
        study.AddChild(studyWords);
        page.AddChild(study);
        Label note = new()
        {
            Name = "Note", AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Text = "Compare on a pair with no scan or model of one of its bones shows both on the whole skeleton. Forget my results… forgets the mix-ups too.",
        };
        Look.FontSize(note, 12);
        note.AddThemeColorOverride("font_color", Look.Dim);
        page.AddChild(note);
        return page;
    }

    /// <summary>Show one of Your results' two tabs; the map follows it (how well each bone is known, or the pair chosen).</summary>
    private void ShowResultsTab(bool mixUps)
    {
        _resultsOnMixUps = mixUps;
        if (_resultsTabEverything != null) _resultsTabEverything.ButtonPressed = !mixUps;
        if (_resultsTabMixUps != null) _resultsTabMixUps.ButtonPressed = mixUps;
        if (_resultsEverything != null) _resultsEverything.Visible = !mixUps;
        if (_resultsMixUps != null) _resultsMixUps.Visible = mixUps;
        if (_resultsMapName != null) _resultsMapName.Text = mixUps ? MixUpsMapHint : ResultsMapHint;
        FillResultsMap();
        FillMixUps();
    }

    private const string MixUpsMapHint = "The pair chosen in the list, on the map. A click on a bone: its pairs alone.";

    private void FillMixUps()
    {
        if (_mixUpsTree is not { } tree || _pack is not { } pack) return;
        string day = StudyDay();
        _mixUpRows = StudyMixUps.Rows(pack, _studyProgress);
        List<MixUpRow> rows = _mixUpsBone.Length > 0 ? _mixUpRows.Where(r => r.Chose == _mixUpsBone || r.For == _mixUpsBone).ToList() : _mixUpRows;
        if (_mixUpChosen is { } chosen && !rows.Any(r => r.Chose == chosen.Chose && r.For == chosen.For)) _mixUpChosen = null;
        if (_mixUpChosen == null && rows.Count > 0) _mixUpChosen = (rows[0].Chose, rows[0].For);
        tree.Clear();
        TreeItem root = tree.CreateItem();
        TreeItem? select = null;
        foreach (MixUpRow row in rows)
        {
            TreeItem item = tree.CreateItem(root);
            item.SetText(0, row.ChoseName);
            item.SetText(1, row.ForName);
            item.SetText(2, row.Times.ToString(CultureInfo.InvariantCulture));
            item.SetTextAlignment(2, HorizontalAlignment.Center);
            item.SetText(3, row.Last.Length > 0 ? StudyResults.When(row.Last, day) : "");
            item.SetText(4, "Compare");
            item.SetCustomColor(4, Look.Accent);
            item.SetCustomColor(3, Look.Quiet);
            item.SetTooltipText(4, Bones.Ui.Tips.Text($"Show {StudyNames.WithThe(row.ForName)} and {StudyNames.WithThe(row.ChoseName)} side by side; with no scan or model of one of them, both on the whole skeleton"));
            item.SetMetadata(0, row.Chose + "|" + row.For);
            if (_mixUpChosen is { } c && c.Chose == row.Chose && c.For == row.For) select = item;
        }
        _mixUpsNone!.Visible = _mixUpRows.Count == 0;
        tree.Visible = _mixUpRows.Count > 0;
        if (select != null)
        {
            select.Select(0);
            tree.ScrollToItem(select);
        }
        int pairs = StudyMixUps.Pairs(_studyProgress).Count;
        _mixUpsStudy!.Disabled = pairs == 0 || StudySessionOn;
        _mixUpsStudy.TooltipText = Bones.Ui.Tips.Text(pairs == 0 ? "Nothing to ask yet: a bone named for another in a counted session is kept as a mix-up"
            : $"A session of My mix-ups: {StudyMixUps.PairsInWords(pairs)}, each asked back to back, the one you chose and the one it was, the pairs you mix up most first");
        if (_resultsOnMixUps) _resultsFigure?.Recolour();
    }

    private void ChooseMixUp(string chose, string wasFor)
    {
        if (_mixUpChosen is { } now && now.Chose == chose && now.For == wasFor) return;
        _mixUpChosen = (chose, wasFor);
        _resultsFigure?.Recolour();
    }

    /// <summary>A click on a bone of the map in My mix-ups: that bone's pairs alone; again, every pair.</summary>
    private void ChooseMixUpsBone(string bone)
    {
        string stem = bone.Length > 0 && _pack?.BoneById(bone) is { } b ? StudyKeys.BoneOf(b) : "";
        _mixUpsBone = stem == _mixUpsBone ? "" : stem;
        _mixUpChosen = null;
        FillMixUps();
        _resultsFigure?.Recolour();
    }

    private Color MixUpsMapColour(string bone)
    {
        if (_pack?.BoneById(bone) is not { } b) return SkeletonLook.NotStudied;
        string stem = StudyKeys.BoneOf(b);
        if (_mixUpChosen is { } pair)
        {
            if (stem == pair.For) return SkeletonLook.Teal;
            if (stem == pair.Chose) return SkeletonLook.Shaky;
        }
        if (_resultsFigure != null && bone == _resultsFigure.Hover) return SkeletonLook.HoverTint;
        return SkeletonLook.NotStudied;
    }

    /// <summary>
    /// Compare from My mix-ups: a scan of the bone it was in the view, and a
    /// scan of the bone named beside it, side by side; with no scan of one of
    /// them, the one that has a scan in the view and both on the whole
    /// skeleton beside it; with none of either, the whole skeleton in the view.
    /// </summary>
    private void CompareMixUp(string chose, string wasFor)
    {
        if (_pack == null || StudySessionOn) return;
        Specimen? forScan = ScanOfStem(wasFor), choseScan = ScanOfStem(chose);
        _resultsWindow?.Hide();
        Specimen? left = forScan ?? choseScan;
        if (left == null)
        {
            string forBone = _pack.Bones.FirstOrDefault(b => StudyKeys.BoneOf(b) == wasFor)?.Id ?? "";
            if (!ShowWholeSkeleton(forBone)) Notice("Neither bone of this pair has a scan or a model yet, so there is nothing to compare.");
            return;
        }
        string askedBone = forScan != null ? forScan.Bone : _pack.Bones.FirstOrDefault(b => StudyKeys.BoneOf(b) == wasFor)?.Id ?? "";
        System.Action open = () =>
        {
            if (forScan != null && choseScan != null)
            {
                if (OpenSideBySide(choseScan.Id, "It was", "You chose") && _side != null)
                {
                    _side.RightWords = $"{StudyMixUps.NameOf(_pack, chose)}  ·  its {ModelWords.One(choseScan)}: {PanelTitleOf(choseScan)}";
                    ShowSideBySideWords();
                }
            }
            else
            {
                string missing = forScan == null ? wasFor : chose;
                OpenSideBySideMap(askedBone, chose, forScan != null ? "It was" : "You chose", "Both",
                    $"{StudyMixUps.NameOf(_pack, missing)} has no scan or model yet: both on the whole skeleton (a map, not bone)", fromMiss: false);
            }
        };
        if (_specimenOnShow?.Id == left.Id) open();
        else ShowSpecimen(left.Id, open);
    }

    /// <summary>Study these pairs now: the ready-made session My mix-ups (or one like it when the collection has none); Your results steps aside.</summary>
    private void StudyMixUpsNow()
    {
        if (StudySessionOn || _pack == null) return;
        SavedSession? readyMade = _studyReadyMade.FirstOrDefault(s => s.Options.Order == SessionOrder.MixUps);
        StudyOptions options = readyMade?.Options.Copy() ?? new StudyOptions { Order = SessionOrder.MixUps, Length = 20 };
        _resultsWindow?.Hide();
        StartStudySession(options, readyMade?.Name ?? "My mix-ups");
    }
}
