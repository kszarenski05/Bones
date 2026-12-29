// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bones.Core;
using Godot;

namespace Bones;

/// <summary>
/// The landmark checklist (L-05, Stage 5; page S2, board S2-checklist): a
/// part of the right edge listing the bone's landmarks from the names
/// catalogue in their order round it, each marked on this scan, not on this
/// scan, or still to do; Mark next, which starts the right kind of mark with
/// the landmark's name chosen and the magnifier on, and goes on to the next
/// as each is marked; a banner over the view while a landmark is being
/// marked (Not on this scan, Skip, Cancel); the counts on the bone's every
/// scan and over its region; a line in the model's Mark menu; and the count
/// on the scan's row of the Skeleton panel. A builder's marks go into the
/// pack's scan; anyone else's stay theirs (hard rule 11), as every mark does.
/// </summary>
public partial class Main
{
    private const int ChecklistMarkNext = 1, ChecklistCopy = 2;
    private const int ChecklistRowMark = 11, ChecklistRowShow = 12, ChecklistRowAbsent = 13, ChecklistRowBack = 14, ChecklistRowName = 100;
    /// <summary>The row menu's lines for choosing how a landmark is marked and for changing its mark (2026-12-10).</summary>
    private const int ChecklistRowMarkAs = 20, ChecklistRowPlaceAgain = 30, ChecklistRowEdit = 31, ChecklistRowNote = 32, ChecklistRowColour = 33, ChecklistRowShowHide = 34, ChecklistRowDelete = 35, ChecklistRowAgainAs = 40;

    /// <summary>The ways a landmark can be marked on the scan, with the tools the Mark menu has: what each is called and what to do.</summary>
    private static readonly (AnnotationKind Kind, string Word, string Menu, string How)[] MarkWays =
    {
        (AnnotationKind.Point, "point", "A point", "one click on it"),
        (AnnotationKind.Line, "line", "A line", "a click where it starts, then where it stops"),
        (AnnotationKind.Area, "area", "A round area", "a click at its centre, then at its edge"),
        (AnnotationKind.Brush, "paint", "A painted area", "paint over it with the brush, then Enter"),
    };

    /// <summary>The kind of mark the names catalogue suggests for a landmark.</summary>
    private static AnnotationKind KindFor(Landmark landmark) => landmark.Mark switch
    {
        "line" => AnnotationKind.Line,
        "area" => AnnotationKind.Area,
        "brush" => AnnotationKind.Brush,
        _ => AnnotationKind.Point,
    };

    /// <summary>The kind of mark being made for the landmark being marked: the catalogue's, or the one the person chose instead.</summary>
    private AnnotationKind _checklistHow = AnnotationKind.Point;
    /// <summary>A mark to take away once the landmark has been marked anew (Mark it again as…); empty otherwise.</summary>
    private string _checklistReplacing = "";

    private Bones.Ui.Part _checklistPart = null!;
    private Bones.Ui.ChoiceRow _checklistFilter = null!;
    private ProgressBar _checklistBar = null!;
    private VBoxContainer _checklistRows = null!;
    private Label _checklistEmpty = null!, _checklistFooter = null!;
    private Button _checklistMenuButton = null!;
    private PopupMenu? _checklistMenu;
    /// <summary>Which lines are shown: 0 all, 1 to do, 2 marked.</summary>
    private int _checklistShowing;
    private List<ChecklistLine> _checklistLines = new();
    private bool _checklistDue;

    // Marking from the checklist: the landmark being marked, whether it goes on to the next, those passed over, and a painted area being painted for it.
    private string _checklistMarking = "", _checklistPaint = "";
    private bool _checklistFlow, _checklistStarting;
    private readonly HashSet<string> _checklistPassed = new();
    private PanelContainer? _markingBanner;
    private Label _markingName = null!, _markingHow = null!;

    // The other scans of the bone's region, read once as a scan is shown, for the counts; the region; the Skeleton panel's row given the count.
    private List<(Bone Bone, List<Annotation> Marks)> _checklistOthers = new();
    private string _checklistRegion = "", _checklistCountRow = "", _checklistCount = "", _checklistCountTip = "";

    /// <summary>The checklist's part of the right edge, after Measurements (S2-checklist).</summary>
    private void BuildChecklistPart(VBoxContainer parts)
    {
        VBoxContainer body = new() { Name = "Checklist" };
        body.AddThemeConstantOverride("separation", 6);

        _checklistBar = new ProgressBar
        {
            Name = "ChecklistBar",
            ShowPercentage = false,
            MinValue = 0,
            MaxValue = 1,
            Step = 0,
            CustomMinimumSize = new Vector2(0f, 6f),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            TooltipText = Bones.Ui.Tips.Text("How many of the bone's landmarks are marked on this scan"),
        };
        _checklistBar.AddThemeStyleboxOverride("background", Bones.Ui.Look.Box(Bones.Ui.Look.Line, 3, 0));
        _checklistBar.AddThemeStyleboxOverride("fill", Bones.Ui.Look.Box(Bones.Ui.Look.Accent, 3, 0));
        body.AddChild(_checklistBar);

        _checklistFilter = new Bones.Ui.ChoiceRow { Name = "ChecklistShow" };
        _checklistFilter.Make(new[]
        {
            ("All", "Show every landmark of the bone"),
            ("To do", "Show only the landmarks still to mark on this scan"),
            ("Marked", "Show only the landmarks marked on this scan"),
        }, 0);
        _checklistFilter.Chosen += at =>
        {
            _checklistShowing = at;
            _checklistFilter.On = at;
            FillChecklistRows();
        };
        HBoxContainer filterRow = new() { Name = "ChecklistShowRow" };
        filterRow.AddChild(_checklistFilter);
        body.AddChild(filterRow);

        _checklistEmpty = new Label { Name = "ChecklistEmpty", AutowrapMode = TextServer.AutowrapMode.WordSmart, Text = "No scan is on show." };
        _checklistEmpty.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
        Bones.Ui.Look.FontSize(_checklistEmpty, 13);
        body.AddChild(_checklistEmpty);

        _checklistRows = new VBoxContainer { Name = "ChecklistRows" };
        _checklistRows.AddThemeConstantOverride("separation", 0);
        body.AddChild(_checklistRows);

        _checklistFooter = new Label { Name = "ChecklistCounts", AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = Control.MouseFilterEnum.Stop,
            TooltipText = Bones.Ui.Tips.Text("How far the marking has come: the landmarks of this bone marked on at least one of its scans, either side, and over its region of the skeleton") };
        _checklistFooter.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
        Bones.Ui.Look.FontSize(_checklistFooter, 12);
        body.AddChild(_checklistFooter);

        _checklistPart = NewRightPart("Landmark checklist", Padded(body, 12, 6),
            "The bone's landmarks from the names catalogue, in their order round the bone: marked on this scan, not on this scan, or still to do. Mark next marks them one after another");
        _checklistPart.Name = "ChecklistPart";
        // NEW beside its name, the counts after it, and its menu at the far end (S2-checklist).
        Label tag = new() { Name = "New", Text = "NEW", VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Stop,
            TooltipText = Bones.Ui.Tips.Text("A new part of the right edge: the landmark checklist") };
        Bones.Ui.Look.FontSize(tag, 10);
        Bones.Ui.Look.MakeStrong(tag);
        tag.AddThemeColorOverride("font_color", Bones.Ui.Look.Window);
        tag.AddThemeStyleboxOverride("normal", Bones.Ui.Look.Box(Bones.Ui.Look.Accent, 3, 2));
        _checklistPart.AddToHeader(tag);
        tag.GetParent().MoveChild(tag, _checklistPart.Heading.GetIndex() + 1);
        _checklistPart.AddToHeader(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        _checklistMenuButton = HeaderButton("⋯", "The checklist's menu: Mark next, and Copy the checklist", () => OpenChecklistMenu(_checklistMenuButton));
        _checklistMenuButton.Name = "ChecklistMenuButton";
        _checklistPart.AddToHeader(_checklistMenuButton);
        parts.AddChild(_checklistPart);
        RefreshChecklist();
    }

    // ---- Keeping it in step ---------------------------------------------------------------

    /// <summary>A scan was shown (or none): what was being marked is given up, and the other scans of the bone's region are read for the counts.</summary>
    private void ChecklistForScan()
    {
        if (_checklistPart == null) return;
        EndMarking(refresh: false);
        _checklistOthers = new List<(Bone, List<Annotation>)>();
        _checklistRegion = "";
        if (_pack != null && _modelPanel.Model is { } model)
        {
            _checklistRegion = RegionOf(model.Bone);
            foreach (Specimen scan in _pack.Specimens)
            {
                if (scan.Id == model.Specimen.Id || _pack.BoneById(scan.Bone) is not { } bone) continue;
                if (ContentPack.StemOf(bone) != ContentPack.StemOf(model.Bone) && (_checklistRegion.Length == 0 || !InRegion(bone, _checklistRegion))) continue;
                _checklistOthers.Add((bone, MarksOfScan(scan)));
            }
        }
        RefreshChecklist();
    }

    /// <summary>The marks of a scan not on show, as its settings file has them, with the person's own on a scan of the collection when they are not building it.</summary>
    private List<Annotation> MarksOfScan(Specimen scan)
    {
        List<Annotation> marks = new();
        if (_pack == null) return marks;
        string product = ModelSettingsStore.PathFor(_pack.DirectoryOf(scan), scan);
        if (File.Exists(product)) marks.AddRange(ModelSettingsStore.Load(product, out _).Annotations);
        if (!IsAuthoring() && !_pack.IsOwn(scan))
        {
            string own = Path.Combine(NotesFolder(), scan.Id + ".json");
            if (File.Exists(own)) marks.AddRange(ModelSettingsStore.Load(own, out _).Annotations);
        }
        return marks;
    }

    /// <summary>The groups a group sits in, from itself up to the top of its tree.</summary>
    private List<string> GroupChain(string groupId)
    {
        List<string> chain = new();
        if (_pack == null) return chain;
        for (string? at = groupId; at != null && !chain.Contains(at) && _pack.Groups.FirstOrDefault(g => g.Id == at) is { } group; at = group.Parent) chain.Add(at);
        return chain;
    }

    /// <summary>
    /// A bone's region for the counts: in the skeleton, the group two below its
    /// top (the skull, the vertebral column, the thorax, the upper limb, the
    /// lower limb); elsewhere the group one below the top (the upper teeth).
    /// The study sets are not regions.
    /// </summary>
    private string RegionOf(Bone bone)
    {
        foreach (string id in bone.Groups)
        {
            List<string> chain = GroupChain(id);
            if (chain.Count == 0 || chain[^1] == "sets") continue;
            return chain.Count >= 3 && chain[^1] == "skeleton" ? chain[^3] : chain.Count >= 2 ? chain[^2] : chain[^1];
        }
        return "";
    }

    private bool InRegion(Bone bone, string region) => bone.Groups.Any(id => GroupChain(id).Contains(region));

    /// <summary>Bring the checklist up to date at the next frame (many changes come together).</summary>
    private void RefreshChecklistSoon() => _checklistDue = true;

    private void OnChecklistModelChanged()
    {
        if (!_checklistStarting) RefreshChecklistSoon();
    }

    /// <summary>Each frame: a mark from the checklist given up (Esc, Cancel, another tool) ends the marking; a painted area finished goes on; the list is brought up to date.</summary>
    private void PollChecklist()
    {
        if (_checklistPart == null || _checklistStarting) return;
        if (_checklistPaint.Length > 0 && !_modelPanel.IsPainting)
        {
            string painted = _checklistPaint;
            _checklistPaint = "";
            // Painted and kept, it is marked; painted with nothing and dropped, the marking ends.
            if (_modelPanel.AllAnnotations().Any(a => a.Id == painted)) AfterMarked();
            else EndMarking();
        }
        else if (_checklistMarking.Length > 0 && _checklistPaint.Length == 0 && _modelPanel.NextLandmark != null && !_modelPanel.IsPicking && !_modelPanel.IsPainting)
            EndMarking();
        if (_checklistDue) RefreshChecklist();
        PlaceMarkingBanner();
    }

    /// <summary>The lines, the counts, the rows, the banner and the Skeleton panel's count, as things stand.</summary>
    private void RefreshChecklist()
    {
        _checklistDue = false;
        if (_checklistPart == null) return;
        Bones.Model.ModelContext? model = _modelPanel.Model;
        if (_pack == null || model == null)
        {
            _checklistLines = new List<ChecklistLine>();
            _checklistEmpty.Text = "No scan is on show.";
            _checklistFooter.Text = "";
            ShowChecklistCountInList("", "");
        }
        else
        {
            List<Annotation> marks = _modelPanel.AllAnnotations().ToList();
            Bone bone = model.Bone;
            _checklistLines = LandmarkChecklist.Lines(_pack, bone, marks, _modelPanel.NotOnScan);
            _checklistEmpty.Text = $"The names catalogue has no landmarks to mark on {Bones.Core.Study.StudyNames.WithThe(_pack.BoneName(bone))}: the marks made on it are named by whoever makes them.";
            string stem = ContentPack.StemOf(bone);
            (int everyMarked, int everyListed) = LandmarkChecklist.EveryScan(_pack, bone,
                new[] { (IEnumerable<Annotation>)marks }.Concat(_checklistOthers.Where(o => ContentPack.StemOf(o.Bone) == stem).Select(o => (IEnumerable<Annotation>)o.Marks)));
            string counts = $"{_pack.BoneName(bone)}, every scan: {everyMarked} of {everyListed}";
            if (_checklistRegion.Length > 0)
            {
                (int regionMarked, int regionListed) = LandmarkChecklist.Region(_pack, _pack.Bones.Where(b => InRegion(b, _checklistRegion)),
                    b => (b.Id == bone.Id ? new[] { (IEnumerable<Annotation>)marks } : Array.Empty<IEnumerable<Annotation>>())
                        .Concat(_checklistOthers.Where(o => o.Bone.Id == b.Id).Select(o => (IEnumerable<Annotation>)o.Marks)));
                counts += $" · {_pack.GroupName(_checklistRegion)}: {regionMarked} of {regionListed}";
            }
            _checklistFooter.Text = _checklistLines.Count > 0 ? counts : "";
            int marked = _checklistLines.Count(l => l.State == LandmarkState.Marked);
            ShowChecklistCountInList(_checklistLines.Count > 0 ? $"{marked} of {_checklistLines.Count}" : "",
                $"{marked} of the {_checklistLines.Count} landmarks of {Bones.Core.Study.StudyNames.WithThe(_pack.BoneName(bone))} are marked on this scan (the landmark checklist, on the right edge)");
        }
        int done = _checklistLines.Count(l => l.State == LandmarkState.Marked);
        _checklistPart.Quiet = _checklistLines.Count > 0 ? LandmarkChecklist.Summary(_checklistLines) : "";
        _checklistBar.Value = _checklistLines.Count > 0 ? (double)done / _checklistLines.Count : 0;
        _checklistBar.Visible = _checklistFilter.Visible = _checklistFooter.Visible = _checklistLines.Count > 0;
        _checklistEmpty.Visible = _checklistLines.Count == 0;
        FillChecklistRows();
        if (_checklistMarking.Length > 0 && _pack?.LandmarkById(_checklistMarking) is { } landmark) ShowMarkingBanner(landmark);
    }

    private void FillChecklistRows()
    {
        foreach (Node child in _checklistRows.GetChildren())
        {
            _checklistRows.RemoveChild(child);
            child.QueueFree();
        }
        string next = _checklistMarking.Length > 0 ? "" : LandmarkChecklist.NextToDo(_checklistLines)?.Landmark.Id ?? "";
        foreach (ChecklistLine line in _checklistLines)
        {
            if (_checklistShowing == 1 && line.State != LandmarkState.ToDo) continue;
            if (_checklistShowing == 2 && line.State != LandmarkState.Marked) continue;
            _checklistRows.AddChild(ChecklistRow(line, line.Landmark.Id == next));
        }
    }

    /// <summary>The words for a kind of mark: "point", "line", "area", "paint".</summary>
    private static string MarkWord(string mark) => mark switch { "line" => "line", "area" => "area", "brush" => "paint", _ => "point" };

    /// <summary>A checklist row's node name: its landmark's id with the dot, which a node's name may not hold, made an underscore.</summary>
    private static string RowNameOf(string landmarkId) => "Row_" + landmarkId.Replace('.', '_');

    private Control ChecklistRow(ChecklistLine line, bool isNext)
    {
        string id = line.Landmark.Id;
        bool marking = id == _checklistMarking;
        PanelContainer row = new() { Name = RowNameOf(id), MouseFilter = Control.MouseFilterEnum.Stop, MouseDefaultCursorShape = Control.CursorShape.PointingHand };
        StyleBoxFlat back = Bones.Ui.Look.Box(isNext || marking ? Bones.Ui.Look.Selected : new Color(0f, 0f, 0f, 0f), 0, 0);
        if (isNext || marking)
        {
            back.BorderColor = Bones.Ui.Look.Accent;
            back.BorderWidthLeft = 3;
        }
        back.ContentMarginLeft = 6;
        back.ContentMarginRight = 4;
        back.ContentMarginTop = 3;
        back.ContentMarginBottom = 3;
        row.AddThemeStyleboxOverride("panel", back);
        HBoxContainer inside = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
        inside.AddThemeConstantOverride("separation", 8);
        row.AddChild(inside);

        Label glyph = new()
        {
            Name = "State",
            Text = line.State switch { LandmarkState.Marked => "✓", LandmarkState.NotOnScan => "–", _ => "" },
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            CustomMinimumSize = new Vector2(16f, 16f),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        Bones.Ui.Look.FontSize(glyph, 10);
        Bones.Ui.Look.MakeStrong(glyph);
        StyleBoxFlat ring = line.State switch
        {
            LandmarkState.Marked => Bones.Ui.Look.Box(Bones.Ui.Look.Accent, 8, 0),
            LandmarkState.NotOnScan => Bones.Ui.Look.Box(Bones.Ui.Look.Field, 8, 0),
            _ => Bones.Ui.Look.Box(new Color(0f, 0f, 0f, 0f), 8, 0, marking ? Bones.Ui.Look.Accent : Bones.Ui.Look.FieldLine, 2),
        };
        glyph.AddThemeStyleboxOverride("normal", ring);
        glyph.AddThemeColorOverride("font_color", line.State == LandmarkState.Marked ? Bones.Ui.Look.Window : Bones.Ui.Look.Quiet);
        inside.AddChild(glyph);

        Label name = new()
        {
            Name = "Name",
            Text = line.Landmark.En,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        Bones.Ui.Look.FontSize(name, 13);
        if (line.State == LandmarkState.NotOnScan) name.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
        inside.AddChild(name);

        if (isNext)
        {
            Button markNext = new()
            {
                Name = "MarkNext",
                Text = "Mark next",
                FocusMode = Control.FocusModeEnum.None,
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                TooltipText = Bones.Ui.Tips.Text($"Mark the {line.Landmark.En.ToLowerInvariant()} ({MarkWord(line.Landmark.Mark)}), then the next still to do, one after another: the name is chosen and the magnifier on"),
            };
            Bones.Ui.Look.FontSize(markNext, 12);
            foreach ((string state, Color colour) in new[] { ("normal", Bones.Ui.Look.Chosen), ("hover", Bones.Ui.Look.Chosen.Lightened(0.06f)), ("pressed", Bones.Ui.Look.Chosen.Lightened(0.06f)) })
            {
                StyleBoxFlat look = Bones.Ui.Look.Box(colour, 5, -1, Bones.Ui.Look.Accent);
                look.ContentMarginLeft = look.ContentMarginRight = 10;
                look.ContentMarginTop = look.ContentMarginBottom = 2;
                markNext.AddThemeStyleboxOverride(state, look);
            }
            markNext.AddThemeColorOverride("font_color", Bones.Ui.Look.TextOnChosen);
            markNext.Pressed += () => MarkLandmark(id, flow: true);
            inside.AddChild(markNext);
        }
        else
        {
            if (line.State == LandmarkState.Marked)
            {
                // ✎: everything that changes its mark, straight from the row (as its right-click).
                Button change = new()
                {
                    Name = "Change", Text = "✎", Flat = true, FocusMode = Control.FocusModeEnum.None, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, CustomMinimumSize = new Vector2(24f, 22f),
                    TooltipText = Bones.Ui.Tips.Text($"Change the mark of the {line.Landmark.En.ToLowerInvariant()}: place it again or paint more, mark it another way (point, line, area, paint), its name, note and colour, hide or delete it"),
                };
                Bones.Ui.Look.FontSize(change, 13);
                change.Pressed += () => OpenChecklistRowMenu(id, change.GetGlobalRect().Position + new Vector2(0f, change.Size.Y + 2f));
                inside.AddChild(change);
            }
            Label state = new()
            {
                Name = "Word",
                Text = line.State switch
                {
                    LandmarkState.Marked => "marked",
                    LandmarkState.NotOnScan => "not on this scan",
                    _ => marking ? "marking…" : MarkWord(line.Landmark.Mark),
                },
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            state.AddThemeColorOverride("font_color", marking ? Bones.Ui.Look.Accent : Bones.Ui.Look.Quiet);
            Bones.Ui.Look.FontSize(state, 12);
            inside.AddChild(state);
        }

        string what = line.State switch
        {
            LandmarkState.Marked => "Marked on this scan: click to go to the mark",
            LandmarkState.NotOnScan => "Set as not on this scan (broken, hidden, not formed): right-click to put it back to mark",
            _ => $"Still to mark ({MarkWord(line.Landmark.Mark)}): click to mark it, and go on from it",
        };
        row.TooltipText = Bones.Ui.Tips.Text($"{line.Landmark.En}{(line.Landmark.Latin.Length > 0 ? " (" + line.Landmark.Latin + ")" : "")}. {what}. Right-click for more");
        row.GuiInput += input =>
        {
            if (input is not InputEventMouseButton { Pressed: true } click) return;
            if (click.ButtonIndex == MouseButton.Right)
            {
                OpenChecklistRowMenu(id, click.GlobalPosition);
                row.AcceptEvent();
            }
            else if (click.ButtonIndex == MouseButton.Left)
            {
                ChecklistRowChosen(id);
                row.AcceptEvent();
            }
        };
        return row;
    }

    /// <summary>A row clicked: a marked landmark's mark is gone to; one still to do is marked, going on from it.</summary>
    private void ChecklistRowChosen(string id)
    {
        if (_checklistLines.FirstOrDefault(l => l.Landmark.Id == id) is not { } line) return;
        if (line.State == LandmarkState.Marked) _modelPanel.Select(line.MarkId, focus: true);
        else if (line.State == LandmarkState.ToDo) MarkLandmark(id, flow: true);
    }

    // ---- Marking from the checklist ----------------------------------------------------------

    /// <summary>
    /// Start marking a landmark: the kind of mark that suits it, its name
    /// chosen for the mark, the magnifier on. With <paramref name="flow"/>,
    /// once it is marked the next still to do is started (Mark next).
    /// </summary>
    /// <param name="how">The kind of mark to make, when the person chose one; the catalogue's kind for the landmark otherwise.</param>
    /// <param name="replacing">A mark of the landmark that the new one takes the place of, once it is made.</param>
    private void MarkLandmark(string id, bool flow, AnnotationKind? how = null, string replacing = "")
    {
        if (_pack?.LandmarkById(id) is not { } landmark || _modelPanel.Model == null || !_modelPanel.CanAddFeatures) return;
        _checklistHow = how ?? KindFor(landmark);
        _checklistReplacing = replacing;
        if (!(flow && _checklistFlow)) _checklistPassed.Clear();
        _checklistStarting = true;
        try
        {
            _checklistMarking = landmark.Id;
            _checklistFlow = flow;
            _checklistPaint = "";
            if (_modelPanel.IsPainting) _modelPanel.StopPainting();
            _modelPanel.CancelPicking();
            _modelPanel.NextLandmark = (landmark.Id, landmark.En);
            if (!_loupeOn) SetLoupe(true);
            _modelPanel.StartPicking(_checklistHow);
        }
        finally
        {
            _checklistStarting = false;
        }
        RefreshChecklist();
    }

    /// <summary>A mark was added named for the landmark being marked. A painted area is waited for until its painting stops.</summary>
    private void OnLandmarkMarked(string id, Annotation mark)
    {
        if (id != _checklistMarking) return;
        if (mark.Kind == AnnotationKind.Brush)
        {
            _checklistPaint = mark.Id;
            return;
        }
        ReplaceOldMark(mark.Id);
        AfterMarked();
    }

    /// <summary>The landmark was marked anew (Mark it again as…): the mark it had before goes, and the new one stays chosen. Ctrl+Z brings the old one back.</summary>
    private void ReplaceOldMark(string newId)
    {
        string old = _checklistReplacing;
        _checklistReplacing = "";
        if (old.Length == 0 || old == newId || _modelPanel.FeatureById(old) == null || _modelPanel.FeatureById(newId) == null) return;
        _modelPanel.Select(old);
        _modelPanel.DeleteSelected();
        _modelPanel.Select(newId);
    }

    private void AfterMarked()
    {
        string done = _checklistMarking;
        RefreshChecklist();
        if (_checklistFlow && done.Length > 0) GoOnFrom(done);
        else EndMarking();
    }

    /// <summary>Go on to the next landmark still to do after one, leaving out those passed over; with none left, the marking ends.</summary>
    private void GoOnFrom(string after)
    {
        RefreshChecklist();
        if (LandmarkChecklist.NextToDo(_checklistLines, after, _checklistPassed) is { } next) MarkLandmark(next.Landmark.Id, flow: true);
        else EndMarking();
    }

    /// <summary>Give up the mark started for the landmark, keeping nothing of it: picking stops, a painted area with nothing painted goes.</summary>
    private void StopMarkingNow()
    {
        _checklistStarting = true;
        try
        {
            _modelPanel.NextLandmark = null;
            if (_modelPanel.IsPainting) _modelPanel.StopPainting();
            _modelPanel.CancelPicking();
            _checklistPaint = "";
        }
        finally
        {
            _checklistStarting = false;
        }
    }

    /// <summary>The marking from the checklist ends: nothing is waiting to be named, and the banner goes.</summary>
    private void EndMarking(bool refresh = true)
    {
        _checklistMarking = "";
        _checklistPaint = "";
        _checklistFlow = false;
        _checklistPassed.Clear();
        _modelPanel.NextLandmark = null;
        if (_markingBanner != null) _markingBanner.Visible = false;
        if (refresh) RefreshChecklist();
    }

    /// <summary>The banner's Not on this scan: set so, and go on to the next.</summary>
    private void ChecklistNotOnScan()
    {
        string id = _checklistMarking;
        if (id.Length == 0 || _pack?.LandmarkById(id) is not { } landmark) return;
        StopMarkingNow();
        _modelPanel.SetNotOnScan(id, landmark.En, true);
        _checklistFlow = true;
        GoOnFrom(id);
    }

    /// <summary>The banner's Skip: leave it to do and go on to the next.</summary>
    private void ChecklistSkip()
    {
        string id = _checklistMarking;
        if (id.Length == 0) return;
        StopMarkingNow();
        _checklistPassed.Add(id);
        _checklistFlow = true;
        GoOnFrom(id);
    }

    /// <summary>The banner's Cancel: stop marking from the checklist, keeping nothing of the mark started.</summary>
    private void ChecklistCancel()
    {
        StopMarkingNow();
        EndMarking();
    }

    // ---- The banner over the view -----------------------------------------------------------

    private void EnsureMarkingBanner()
    {
        if (_markingBanner != null || _viewArea == null) return;
        _markingBanner = new PanelContainer { Name = "MarkingBanner", Visible = false, MouseFilter = Control.MouseFilterEnum.Stop };
        StyleBoxFlat box = Bones.Ui.Look.Box(Bones.Ui.Look.Panel, 6, -1, Bones.Ui.Look.Accent);
        box.ContentMarginLeft = box.ContentMarginRight = 12;
        box.ContentMarginTop = box.ContentMarginBottom = 8;
        _markingBanner.AddThemeStyleboxOverride("panel", box);
        // Two lines, to fit the view's middle with both edges open: what is being marked and the three buttons; under them, how to mark it.
        VBoxContainer lines = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
        lines.AddThemeConstantOverride("separation", 4);
        HBoxContainer row = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 10);
        _markingName = new Label { Name = "MarkingName", VerticalAlignment = VerticalAlignment.Center, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
        Bones.Ui.Look.FontSize(_markingName, 13);
        Bones.Ui.Look.MakeStrong(_markingName);
        row.AddChild(_markingName);
        row.AddChild(BannerButton("MarkingNotOnScan", "Not on this scan", "This scan does not show it (broken, hidden, not formed): set it so on the checklist, and go on to the next", ChecklistNotOnScan));
        row.AddChild(BannerButton("MarkingSkip", "Skip", "Leave it still to do, and go on to the next", ChecklistSkip));
        row.AddChild(BannerButton("MarkingCancel", "Cancel", "Stop marking from the checklist, keeping nothing of this mark", ChecklistCancel));
        lines.AddChild(row);
        _markingHow = new Label { Name = "MarkingHow", MouseFilter = Control.MouseFilterEnum.Ignore };
        _markingHow.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
        Bones.Ui.Look.FontSize(_markingHow, 12);
        lines.AddChild(_markingHow);
        // How it is marked: the catalogue's suggestion lit as marking starts; any of the four may be chosen instead (2026-12-10).
        HBoxContainer waysRow = new() { Name = "MarkingWaysRow", MouseFilter = Control.MouseFilterEnum.Ignore };
        waysRow.AddThemeConstantOverride("separation", 8);
        Label waysWord = new() { Text = "Mark it as", VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        waysWord.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
        Bones.Ui.Look.FontSize(waysWord, 12);
        waysRow.AddChild(waysWord);
        _markingWays = new Bones.Ui.ChoiceRow { Name = "MarkingWays" };
        _markingWays.Make(MarkWays.Select(w => (char.ToUpperInvariant(w.Word[0]) + w.Word[1..], $"Mark this landmark as {w.Menu.ToLowerInvariant()}: {w.How}")).ToArray(), 0);
        for (int i = 0; i < _markingWays.Count; i++) Bones.Ui.Look.FontSize(_markingWays.ButtonAt(i), 12);
        _markingWays.Chosen += index =>
        {
            if (index < 0 || index >= MarkWays.Length || _checklistMarking.Length == 0 || MarkWays[index].Kind == _checklistHow) return;
            MarkLandmark(_checklistMarking, _checklistFlow, MarkWays[index].Kind, _checklistReplacing);
        };
        waysRow.AddChild(_markingWays);
        lines.AddChild(waysRow);
        _markingBanner.AddChild(lines);
        // Over the view, not laid out with it: the view's middle is a row of its own (the tool's hint, the gyro ball's corner).
        _markingBanner.TopLevel = true;
        _markingBanner.ZIndex = 5;
        _viewArea.AddChild(_markingBanner);
    }

    /// <summary>Keep the banner at the bottom left of the view's open middle, as small as its words allow.</summary>
    private void PlaceMarkingBanner()
    {
        if (_markingBanner is not { Visible: true } banner || _viewArea == null) return;
        Vector2 size = banner.GetCombinedMinimumSize();
        if (banner.Size != size) banner.Size = size;
        Rect2 view = _viewArea.GetGlobalRect();
        Vector2 at = new(view.Position.X + 24f, view.End.Y - 24f - size.Y);
        if (banner.GlobalPosition != at) banner.GlobalPosition = at;
    }

    private static Button BannerButton(string name, string text, string tip, System.Action pressed)
    {
        Button button = new() { Name = name, Text = text, FocusMode = Control.FocusModeEnum.None, TooltipText = Bones.Ui.Tips.Text(tip) };
        Bones.Ui.Look.FontSize(button, 13);
        button.Pressed += pressed;
        return button;
    }

    /// <summary>The banner's row of ways, with the one in hand lit.</summary>
    private void ShowMarkingWays()
    {
        if (_markingWays == null) return;
        int at = System.Array.FindIndex(MarkWays, w => w.Kind == _checklistHow);
        if (at >= 0 && _markingWays.On != at) _markingWays.On = at;
    }

    private Bones.Ui.ChoiceRow? _markingWays;

    private void ShowMarkingBanner(Landmark landmark)
    {
        EnsureMarkingBanner();
        if (_markingBanner == null) return;
        _markingName.Text = "Marking: " + landmark.En;
        _markingHow.Text = _checklistHow switch
        {
            AnnotationKind.Line => "a line · click where it starts, then where it stops",
            AnnotationKind.Area => "an area · click its centre, then its edge",
            AnnotationKind.Brush => "an area to paint · paint over it, then Enter",
            _ => "a point · click it",
        } + (_loupeOn ? " · the magnifier is on" : "");
        ShowMarkingWays();
        _markingBanner.Visible = true;
        PlaceMarkingBanner();
    }

    // ---- The Skeleton panel's count ------------------------------------------------------

    /// <summary>The count on the Skeleton panel's row of the scan on show ("3 of 16"); the row that had it before loses it.</summary>
    private void ShowChecklistCountInList(string text, string tip)
    {
        _checklistCount = text;
        _checklistCountTip = tip;
        if (_tree == null) return;
        if (_checklistCountRow.Length > 0 && RowWith(_checklistCountRow) is { } was) was.SetText(1, "");
        _checklistCountRow = "";
        if (text.Length == 0 || _specimenOnShow is not { } scan) return;
        string rowId = RowWith(SpecimenPrefix + scan.Id) != null ? SpecimenPrefix + scan.Id : scan.Bone;
        if (RowWith(rowId) is not { } row) return;
        row.SetText(1, text);
        row.SetTextAlignment(1, HorizontalAlignment.Right);
        row.SetCustomColor(1, Bones.Ui.Look.Quiet);
        row.SetTooltipText(1, Bones.Ui.Tips.Text(tip));
        _checklistCountRow = rowId;
    }

    /// <summary>The bone list was filled again: the count goes back on the scan's row.</summary>
    private void ReapplyChecklistCount()
    {
        _checklistCountRow = "";
        ShowChecklistCountInList(_checklistCount, _checklistCountTip);
    }

    // ---- Menus ---------------------------------------------------------------------------------

    /// <summary>The Mark menu's Landmark checklist: the right edge and the part opened, and brought into view.</summary>
    private void ShowChecklist()
    {
        _rightDock.Collapsed = false;
        WindowChanged();
        if (!_checklistPart.Open)
        {
            _checklistPart.Open = true;
            SaveLayout();
        }
        RefreshChecklist();
        ScrollContainer scroll = _modelPanel.Parts.GetParent<ScrollContainer>();
        Callable.From(() => scroll.EnsureControlVisible(_checklistPart)).CallDeferred();
    }

    private PopupMenu NewChecklistMenu()
    {
        if (_checklistMenu != null && IsInstanceValid(_checklistMenu)) _checklistMenu.QueueFree();
        PopupMenu menu = new() { Name = "ChecklistMenu" };
        AddChild(menu);
        menu.PopupHide += () => Callable.From(() => { if (IsInstanceValid(menu)) menu.QueueFree(); }).CallDeferred();
        _checklistMenu = menu;
        return menu;
    }

    private void OpenChecklistMenu(Control from)
    {
        PopupMenu menu = NewChecklistMenu();
        ChecklistLine? next = LandmarkChecklist.NextToDo(_checklistLines);
        menu.AddItem("Mark next", ChecklistMarkNext);
        Bones.Ui.Tips.Line(menu, ChecklistMarkNext, next != null ? $"Mark the {next.Landmark.En.ToLowerInvariant()}, then the next still to do, one after another" : "Nothing is left to mark on this scan");
        menu.SetItemDisabled(menu.GetItemIndex(ChecklistMarkNext), next == null || _modelPanel.Model == null);
        menu.AddItem("Copy the checklist", ChecklistCopy);
        Bones.Ui.Tips.Line(menu, ChecklistCopy, "Put the checklist on the clipboard as text: each landmark and where it stands on this scan");
        menu.SetItemDisabled(menu.GetItemIndex(ChecklistCopy), _checklistLines.Count == 0);
        menu.IdPressed += chosen =>
        {
            if (chosen == ChecklistMarkNext && LandmarkChecklist.NextToDo(_checklistLines) is { } first) MarkLandmark(first.Landmark.Id, flow: true);
            else if (chosen == ChecklistCopy) DisplayServer.ClipboardSet(ChecklistText());
        };
        Rect2 at = from.GetGlobalRect();
        menu.Popup(new Rect2I((Vector2I)(at.Position + new Vector2(0f, at.Size.Y + 2f)), Vector2I.Zero));
    }

    /// <summary>The checklist as text, for the clipboard.</summary>
    private string ChecklistText()
    {
        if (_pack == null || _modelPanel.Model is not { } model) return "";
        List<string> lines = new() { $"{_pack.BoneDisplayName(model.Bone)}, {model.Specimen.Id}: landmarks {LandmarkChecklist.Summary(_checklistLines)}" };
        lines.AddRange(_checklistLines.Select(l => l.State switch
        {
            LandmarkState.Marked => $"[x] {l.Landmark.En}",
            LandmarkState.NotOnScan => $"[-] {l.Landmark.En} (not on this scan)",
            _ => $"[ ] {l.Landmark.En}",
        }));
        if (_checklistFooter.Text.Length > 0) lines.Add(_checklistFooter.Text);
        return string.Join("\n", lines);
    }

    /// <summary>The marks of this scan the person may change that are named for no landmark of the bone: points, lines, areas and painted areas.</summary>
    private List<Annotation> ChecklistMarksNamedOutside()
    {
        if (_pack == null || _modelPanel.Model is not { } model) return new List<Annotation>();
        return LandmarkChecklist.NamedOutside(_pack, model.Bone, model.Authoring ? model.Product.Annotations : model.Own.Annotations);
    }

    private void OpenChecklistRowMenu(string id, Vector2 at)
    {
        if (_checklistLines.FirstOrDefault(l => l.Landmark.Id == id) is not { } line) return;
        PopupMenu menu = NewChecklistMenu();
        string name = line.Landmark.En.ToLowerInvariant();
        if (line.State == LandmarkState.Marked)
        {
            menu.AddItem("Go to the mark", ChecklistRowShow);
            Bones.Ui.Tips.Line(menu, ChecklistRowShow, $"Choose the mark of the {name} and turn the scan so that it faces you");
        }
        else
        {
            menu.AddItem("Mark it", ChecklistRowMark);
            Bones.Ui.Tips.Line(menu, ChecklistRowMark, $"Mark the {name} ({MarkWord(line.Landmark.Mark)}), its name chosen, then go on to the next still to do");
            // Another way of marking it than the catalogue suggests: any of the Mark menu's tools.
            if (line.State == LandmarkState.ToDo)
            {
            PopupMenu ways = new() { Name = "ChecklistMarkAs" };
            for (int i = 0; i < MarkWays.Length; i++)
            {
                bool suggested = MarkWays[i].Kind == KindFor(line.Landmark);
                ways.AddItem(MarkWays[i].Menu + (suggested ? "  (suggested)" : ""), ChecklistRowMarkAs + i);
                Bones.Ui.Tips.Line(ways, ChecklistRowMarkAs + i, $"Mark the {name} as {MarkWays[i].Menu.ToLowerInvariant()}: {MarkWays[i].How}. Its name is chosen for the mark");
            }
            ways.IdPressed += chosen =>
            {
                int index = (int)chosen - ChecklistRowMarkAs;
                if (index >= 0 && index < MarkWays.Length) MarkLandmark(id, flow: false, how: MarkWays[index].Kind);
            };
            menu.AddSubmenuNodeItem("Mark it as", ways);
            Bones.Ui.Tips.LineAt(menu, menu.ItemCount - 1, $"Choose how the {name} is shown on the scan: a point, a line, a round area or a painted area");
            menu.SetItemDisabled(menu.ItemCount - 1, !_modelPanel.CanAddFeatures);
            }
        }
        // Its mark changed from here: its place, the way it is marked, its name, note and colour, shown or hidden, deleted.
        if (line.State == LandmarkState.Marked && _modelPanel.FeatureById(line.MarkId) is { } marked)
        {
            bool mine = _modelPanel.MayEdit(line.MarkId);
            string cannot = "This mark comes with the collection: only whoever builds the collection can change it";
            bool paint = marked.Kind == AnnotationKind.Brush;
            menu.AddSeparator();
            menu.AddItem(paint ? "Paint more" : "Place it again", ChecklistRowPlaceAgain);
            Bones.Ui.Tips.Line(menu, ChecklistRowPlaceAgain, !mine ? cannot : paint ? $"Pick the brush up again on the {name}: add to its painted area or trim it. The paint already there stays" : $"Pick the place of the {name} on the scan again. Its name, note and colour are kept");
            menu.SetItemDisabled(menu.GetItemIndex(ChecklistRowPlaceAgain), !mine);
            PopupMenu again = new() { Name = "ChecklistAgainAs" };
            for (int i = 0; i < MarkWays.Length; i++)
            {
                again.AddItem(MarkWays[i].Menu + (MarkWays[i].Kind == marked.Kind ? "  (as it is now)" : ""), ChecklistRowAgainAs + i);
                Bones.Ui.Tips.Line(again, ChecklistRowAgainAs + i, $"Mark the {name} anew as {MarkWays[i].Menu.ToLowerInvariant()}: {MarkWays[i].How}. The new mark takes the place of the one it has; Ctrl+Z brings the old one back");
            }
            again.IdPressed += chosen =>
            {
                int index = (int)chosen - ChecklistRowAgainAs;
                if (index >= 0 && index < MarkWays.Length) MarkLandmark(id, flow: false, how: MarkWays[index].Kind, replacing: line.MarkId);
            };
            menu.AddSubmenuNodeItem("Mark it again as", again);
            Bones.Ui.Tips.LineAt(menu, menu.ItemCount - 1, !mine ? cannot : $"Show the {name} another way: as a point, a line, a round area or a painted area, in place of the mark it has");
            menu.SetItemDisabled(menu.ItemCount - 1, !mine || !_modelPanel.CanAddFeatures);
            menu.AddItem("Change its name…", ChecklistRowEdit);
            Bones.Ui.Tips.Line(menu, ChecklistRowEdit, !mine ? cannot : "Type another name for this mark, in the list where it is kept. A name outside the names catalogue takes it off the checklist");
            menu.SetItemDisabled(menu.GetItemIndex(ChecklistRowEdit), !mine);
            menu.AddItem("Write its note…", ChecklistRowNote);
            Bones.Ui.Tips.Line(menu, ChecklistRowNote, !mine ? cannot : "Write or change the note kept with this mark");
            menu.SetItemDisabled(menu.GetItemIndex(ChecklistRowNote), !mine);
            menu.AddItem("Its colour…", ChecklistRowColour);
            Bones.Ui.Tips.Line(menu, ChecklistRowColour, !mine ? cannot : "Choose the mark's colour on the scan and in the lists");
            menu.SetItemDisabled(menu.GetItemIndex(ChecklistRowColour), !mine);
            menu.AddItem(marked.Shown ? "Hide the mark" : "Show the mark", ChecklistRowShowHide);
            Bones.Ui.Tips.Line(menu, ChecklistRowShowHide, marked.Shown ? "Take the mark off the scan for now; it stays in the list and on the checklist" : "Show the mark on the scan again");
            menu.AddItem("Delete the mark", ChecklistRowDelete);
            Bones.Ui.Tips.Line(menu, ChecklistRowDelete, !mine ? cannot : $"Delete the mark of the {name}: it is then still to mark. Ctrl+Z takes this back");
            menu.SetItemDisabled(menu.GetItemIndex(ChecklistRowDelete), !mine);
        }
        if (line.State == LandmarkState.ToDo)
        {
            menu.AddItem("Not on this scan", ChecklistRowAbsent);
            Bones.Ui.Tips.Line(menu, ChecklistRowAbsent, $"This scan does not show the {name} (broken, hidden, not formed): set it so");
        }
        if (line.State == LandmarkState.NotOnScan)
        {
            bool canPutBack = _modelPanel.CanPutBackOnScan(id);
            menu.AddItem("Put it back to mark", ChecklistRowBack);
            Bones.Ui.Tips.Line(menu, ChecklistRowBack, canPutBack ? $"Take back \"not on this scan\": the {name} is to mark again" : "The collection's scan sets it so: only whoever builds the collection can put it back");
            menu.SetItemDisabled(menu.GetItemIndex(ChecklistRowBack), !canPutBack);
        }
        List<Annotation> outside = line.State == LandmarkState.Marked ? new List<Annotation>() : ChecklistMarksNamedOutside();
        if (line.State != LandmarkState.Marked)
        {
            if (outside.Count > 0)
            {
                PopupMenu marks = new() { Name = "ChecklistMarks" };
                for (int i = 0; i < outside.Count; i++)
                {
                    string markName = outside[i].Name.Trim().Length > 0 ? outside[i].Name.Trim() : "(no name)";
                    marks.AddItem(markName, ChecklistRowName + i);
                    Bones.Ui.Tips.Line(marks, ChecklistRowName + i, $"Rename the mark \"{markName}\" \"{line.Landmark.En}\": it then marks the {name} on the checklist and in study sessions");
                }
                marks.IdPressed += chosen =>
                {
                    int index = (int)chosen - ChecklistRowName;
                    if (index < 0 || index >= outside.Count) return;
                    _modelPanel.Select(outside[index].Id);
                    _modelPanel.Rename(line.Landmark.En);
                    RefreshChecklist();
                };
                menu.AddSubmenuNodeItem("Give a mark its name", marks);
                Bones.Ui.Tips.LineAt(menu, menu.ItemCount - 1, $"A mark of this scan already on the {name} but named otherwise: give it the landmark's name");
            }
            else
            {
                menu.AddItem("Give a mark its name", ChecklistRowName - 1);
                Bones.Ui.Tips.Line(menu, ChecklistRowName - 1, "No mark of this scan that you may change is named outside the names catalogue");
                menu.SetItemDisabled(menu.GetItemIndex(ChecklistRowName - 1), true);
            }
        }
        menu.IdPressed += chosen =>
        {
            switch ((int)chosen)
            {
                case ChecklistRowShow: _modelPanel.Select(line.MarkId, focus: true); break;
                case ChecklistRowMark: MarkLandmark(id, flow: true); break;
                case ChecklistRowAbsent: _modelPanel.SetNotOnScan(id, line.Landmark.En, true); RefreshChecklist(); break;
                case ChecklistRowBack: _modelPanel.SetNotOnScan(id, line.Landmark.En, false); RefreshChecklist(); break;
                case ChecklistRowPlaceAgain: _modelPanel.Select(line.MarkId, focus: true); _modelPanel.PlaceAgain(line.MarkId); break;
                case ChecklistRowEdit: ShowRightPage(_modelPanel.PageOf(line.MarkId)); _modelPanel.BeginEdit(line.MarkId); break;
                case ChecklistRowNote: ShowRightPage(_modelPanel.PageOf(line.MarkId)); _modelPanel.BeginNotes(line.MarkId); break;
                case ChecklistRowColour: OpenColourChooser(line.MarkId, at); break;
                case ChecklistRowShowHide: if (_modelPanel.FeatureById(line.MarkId) is { } toggled) _modelPanel.SetShownFor(line.MarkId, !toggled.Shown); break;
                case ChecklistRowDelete: _modelPanel.Select(line.MarkId); _modelPanel.DeleteSelected(); RefreshChecklist(); break;
            }
        };
        menu.Popup(new Rect2I((Vector2I)at, Vector2I.Zero));
    }
}
