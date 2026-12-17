// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using Bones.Core;
using Bones.Model;
using Godot;

namespace Bones;

/// <summary>
/// Attachments on the bone (Stage 10, piece 10d; page S7 as answered,
/// D-275 answer 3a; board S7-attach): the model's menu › Mark › Show
/// attachments draws, from the collection's facts and the person's own,
/// each muscle's origin red and insertion blue, hatched so that it never
/// reads as bone, named beside the bone, with a strip over the view saying
/// where they come from and how many (× takes them away). An attachment on a
/// landmark is drawn wherever that landmark is marked on the scan on show
/// (an area or paint as it is; a point as a small round patch of surface
/// about it, a line as a band along it); one painted for it, on its painted
/// area of that scan; otherwise it is listed only. Drawn aids: worked out
/// afresh as things change, never saved into the scan. Hidden while a study
/// session, its end or Learn this bone has the bone. With no mark chosen,
/// Facts lists them (10d-2): Both, Origins, Insertions and Names, a row for
/// each facing the view (a click: that muscle alone), the rest in words.
/// </summary>
public partial class Main
{
    private bool _attachmentsOn;
    private AttachmentLayer _attachmentLayer = null!;
    private AttachmentNames _attachmentNames = null!;
    private AttachmentPlan? _attachmentPlan;
    /// <summary>Which are shown (Both, Origins, Insertions) and one muscle alone: chosen in Facts' list (10d-2); Both and all as Bones starts.</summary>
    private string _attachmentShow = AttachmentShow.Both, _attachmentAlone = "";
    /// <summary>Facts' Names ✓: the names beside the bone drawn (as Bones starts) or not.</summary>
    private bool _attachmentNamesOn = true;
    /// <summary>Each mark the attachments shown lie on: where its area is and which way it faces, in the layer's coordinates (for Facts' list: which face the view).</summary>
    private readonly Dictionary<string, (Vector3 Anchor, Vector3 Normal)> _attachmentSpots = new();
    /// <summary>Counts the drawings, so that Facts' list follows each; and which of those shown face the view now, with the side seen.</summary>
    private int _attachmentDraws;
    private string _attachmentFacingKey = "";
    private string _attachmentKey = "";
    private PanelContainer? _attachStrip;
    private HFlowContainer _attachRow = null!;
    private Label _attachFrom = null!, _attachWhy = null!, _attachDrawn = null!;
    private HBoxContainer _attachCounts = null!;

    /// <summary>A point's mark is drawn as a round patch of surface this share of the scan's half-size across; a line's as a band half as wide.</summary>
    private const float AttachmentPointShare = 0.05f, AttachmentLineShare = 0.025f;

    /// <summary>The attachments are drawn now: Show attachments is on, a scan of the collection's bones is on show, and no study session, session's end or walk has the bone.</summary>
    private bool AttachmentsActive => _attachmentsOn && _pack != null && _specimenOnShow != null && _modelPanel.Model != null && !StudySessionOn && !_sessionEndOn && !LearnOn;

    /// <summary>The layer on the bone and the names beside it, made with the marks' layer.</summary>
    private void BuildAttachmentLayer(CanvasLayer layer)
    {
        _attachmentLayer = new AttachmentLayer { Name = "Attachments" };
        AddChild(_attachmentLayer);
        _attachmentNames = new AttachmentNames { Name = "AttachmentNames", ShowNames = _attachmentNamesOn };
        _attachmentNames.Bone = () => _subject == null ? null : SubjectBox();
        _attachmentNames.Room = () => _viewArea?.GetGlobalRect() ?? new Rect2(Vector2.Zero, GetViewport().GetVisibleRect().Size);
        layer.AddChild(_attachmentNames);
    }

    private void SetAttachments(bool on)
    {
        if (_attachmentsOn == on) return;
        _attachmentsOn = on;
        _attachmentAlone = "";
        RefreshStateLine();
        // A key no state gives, so that the next poll draws them, or takes them away.
        _attachmentKey = "?";
        PollAttachments();
    }

    /// <summary>Each frame: the attachments follow the scan, its marks and paint, the facts, the surface being ready, and a session starting or ending.</summary>
    private void PollAttachments()
    {
        if (_attachmentLayer == null) return;
        if (!_attachmentsOn && _attachmentKey.Length == 0) return;
        string key = AttachmentsKey();
        if (key != _attachmentKey)
        {
            _attachmentKey = key;
            DrawAttachments();
        }
        PlaceAttachStrip();
        // Facts' list follows which of them face the view as the bone turns.
        _attachmentFacingKey = AttachmentsListed ? AttachmentSeenFrom() + ":" + string.Concat(_attachmentPlan!.Shown.Select(a => AttachmentFaces(a) ? '1' : '0')) : "";
    }

    /// <summary>What the drawing depends on.</summary>
    private string AttachmentsKey()
    {
        if (!_attachmentsOn) return "";
        if (!AttachmentsActive) return "off";
        IEnumerable<string> marks = _modelPanel.AllAnnotations().Where(a => LandmarkChecklist.MarkingKinds.Contains(a.Kind))
            .Select(a => $"{a.Id}:{a.Name}:{a.Kind}:{a.Radius}:{a.Start[0]}:{a.Path.Count}:{a.Painted.Count}:{a.PaintedOf}");
        IEnumerable<string> facts = _pack!.Facts.Concat(_ownFacts.Facts).Where(f => f.Kind == FactKinds.Attaches)
            .Select(f => $"{f.Id}:{f.What}:{f.Role}:{f.Landmark}:{f.Drawn}:{f.Scan}:{f.Feature}");
        return $"on|{_specimenOnShow!.Id}|{_surface != null}|{_subjectRadius}|{_attachmentShow}|{_attachmentAlone}|{string.Join(",", marks)}|{string.Join(",", facts)}";
    }

    /// <summary>Work out the attachments on the scan on show and draw them, their names and the strip.</summary>
    private void DrawAttachments()
    {
        _attachmentLayer.Clear();
        _attachmentPlan = null;
        _attachmentSpots.Clear();
        _attachmentDraws++;
        if (!AttachmentsActive)
        {
            _attachmentNames.Set(System.Array.Empty<AttachmentNames.Entry>());
            if (_attachStrip != null) _attachStrip.Visible = false;
            return;
        }
        List<Annotation> marks = _modelPanel.AllAnnotations().ToList();
        AttachmentPlan plan = FactAttachments.Of(_pack!, _ownFacts.Facts, _modelPanel.Model!.Bone, _specimenOnShow!.Id, marks, _attachmentShow, _attachmentAlone);
        _attachmentPlan = plan;
        // The areas lie on the scan's surface: drawn once it is prepared (it is asked for here, and the key sees it arrive).
        if (plan.Areas.Count > 0 && _surface == null) EnsureSurface();
        List<AttachmentNames.Entry> names = new();
        float lift = _subjectRadius * 0.004f * 1.8f;
        if (_surface is { } graph)
        {
            foreach (AttachmentArea area in plan.Areas)
            {
                if (marks.FirstOrDefault(m => m.Id == area.MarkId) is not { } mark) continue;
                _attachmentLayer.AddArea(area, graph, AttachmentTriangles(mark, graph), lift);
            }
            // Where every mark of those shown lies and faces, drawn or not (one muscle alone draws only its own), for Facts' list.
            foreach (AttachmentLayer.Drawn drawn in _attachmentLayer.Areas) _attachmentSpots[drawn.MarkId] = (drawn.Anchor, drawn.Normal);
            foreach (string markId in plan.Shown.SelectMany(a => a.MarkIds).Distinct().ToList())
            {
                if (_attachmentSpots.ContainsKey(markId) || marks.FirstOrDefault(m => m.Id == markId) is not { } other) continue;
                if (AttachmentLayer.SpotOf(graph, AttachmentTriangles(other, graph), lift) is { } spot) _attachmentSpots[markId] = spot;
            }
        }
        foreach (AttachmentLayer.Drawn drawn in _attachmentLayer.Areas)
            foreach (AttachmentOnBone attachment in drawn.Attachments)
                names.Add(new AttachmentNames.Entry
                {
                    Anchor = _attachmentLayer.GlobalTransform * drawn.Anchor, Normal = (_attachmentLayer.GlobalBasis * drawn.Normal).Normalized(),
                    Name = attachment.Name, RoleWord = attachment.RoleWord, Line = AttachmentLayer.TintOf(drawn.Role), Words = AttachmentLayer.WordsOf(drawn.Role),
                });
        _attachmentNames.Set(names);
        ShowAttachStrip();
    }

    /// <summary>
    /// The surface an attachment is drawn on, for a mark: an area's round
    /// patch, paint's painted triangles, a round patch about a point, a band
    /// along a line (both sized by the scan).
    /// </summary>
    private List<int> AttachmentTriangles(Annotation mark, SurfaceGraph graph)
    {
        int Nearest(double[] at) => at.Length == 3 ? graph.NearestPoint(at[0], at[1], at[2]) : -1;
        double pointRadius = _subjectRadius * AttachmentPointShare, band = _subjectRadius * AttachmentLineShare;
        switch (mark.Kind)
        {
            case AnnotationKind.Area:
            {
                int centre = Nearest(mark.Start);
                return centre < 0 ? new List<int>() : graph.Patch(centre, mark.Radius > 0 ? mark.Radius : pointRadius);
            }
            case AnnotationKind.Brush:
                return mark.PaintedOf == graph.PointCount && mark.Painted.Count > 0 ? graph.TrianglesAmong(Measure.FromRuns(mark.Painted, graph.PointCount)) : new List<int>();
            case AnnotationKind.Point:
            {
                int centre = Nearest(mark.Start);
                return centre < 0 ? new List<int>() : graph.Patch(centre, pointRadius);
            }
            case AnnotationKind.Line:
            {
                List<double[]> path = mark.Path.Count >= 2 ? mark.Path : new List<double[]> { mark.Start, mark.Stop.Length == 3 ? mark.Stop : mark.Start };
                // About two dozen spots along it, each a small round patch; together a band.
                int step = System.Math.Max(1, path.Count / 24);
                HashSet<int> seen = new();
                List<int> triangles = new();
                for (int i = 0; i < path.Count; i += step)
                    AddPatch(path[i]);
                AddPatch(path[^1]);
                return triangles;

                void AddPatch(double[] at)
                {
                    int centre = Nearest(at);
                    if (centre < 0) return;
                    foreach (int triangle in graph.Patch(centre, band))
                        if (seen.Add(triangle)) triangles.Add(triangle);
                }
            }
            default:
                return new List<int>();
        }
    }

    // ---- Facts' list of them (10d-2) --------------------------------------------------------

    /// <summary>Facts lists the attachments: they are on, drawn for a scan on show, and no mark is chosen (S7-attach).</summary>
    private bool AttachmentsListed => AttachmentsActive && _attachmentPlan != null && ChosenMark() == null;

    /// <summary>What Facts' list depends on, for the Facts part's key: each drawing, Names, and which face the view; with no list, whether they are on (for Show them on the bone).</summary>
    private string AttachmentsFactsKey() =>
        AttachmentsListed ? $"list|{_attachmentDraws}|{_attachmentNamesOn}|{_attachmentFacingKey}" : _attachmentsOn ? "on" : "off";

    /// <summary>Both, Origins or Insertions, from Facts' list: the muscle alone is let go.</summary>
    private void SetAttachmentShow(string show)
    {
        if (!AttachmentShow.All.Contains(show) || show == _attachmentShow) return;
        _attachmentShow = show;
        _attachmentAlone = "";
        PollAttachments();
    }

    /// <summary>A click on a row of Facts' list: that muscle alone, lit; again: all.</summary>
    private void SetAttachmentAlone(string name)
    {
        _attachmentAlone = _attachmentAlone.Equals(name, System.StringComparison.OrdinalIgnoreCase) ? "" : name;
        PollAttachments();
    }

    /// <summary>Facts' Names ✓: the names beside the bone, on or off.</summary>
    private void SetAttachmentNames(bool on)
    {
        _attachmentNamesOn = on;
        _attachmentNames.ShowNames = on;
        _attachmentNames.QueueRedraw();
    }

    /// <summary>Whether an attachment's area (any of them) faces the view; one whose areas are not worked out yet counts as facing.</summary>
    private bool AttachmentFaces(AttachmentOnBone attachment)
    {
        bool known = false;
        foreach (string id in attachment.MarkIds)
        {
            if (!_attachmentSpots.TryGetValue(id, out (Vector3 Anchor, Vector3 Normal) spot)) continue;
            known = true;
            if (AttachmentNames.Faces(_rig.Camera, _attachmentLayer.GlobalTransform * spot.Anchor, (_attachmentLayer.GlobalBasis * spot.Normal).Normalized())) return true;
        }
        return !known;
    }

    /// <summary>The view looks at the scan's front or its back (within about 45 degrees), for a scan whose views are set up; "" otherwise.</summary>
    private string AttachmentSeenFrom()
    {
        if (_subject == null || !IsInstanceValid(_subject) || _modelPanel.Model?.Views is not { Orientation: { } orientation }) return "";
        Vector3 front = (_subject.GlobalBasis * V(AnatomicalFrame.DirectionOf(orientation, BodyDirection.Anterior))).Normalized();
        float along = front.Dot(_rig.Camera.GlobalBasis.Z);
        return along > 0.7f ? AttachmentListing.Front : along < -0.7f ? AttachmentListing.Behind : "";
    }

    /// <summary>
    /// Facts with the attachments shown and no mark chosen (board S7-attach):
    /// "<Bone> · attachments on the bone"; Both · Origins · Insertions and
    /// Names ✓; those facing the view by role, each a row with its key (a
    /// click: that muscle alone, lit; again: all); those on the far side in
    /// words; those not drawn on this scan, with why; the sources' line.
    /// </summary>
    private void FillAttachmentsList(AttachmentPlan plan, FactSheet boneSheet)
    {
        AttachmentListing listing = FactAttachments.Listing(plan, AttachmentFaces, AttachmentSeenFrom());
        _factsPart.Quiet = "attachments";

        HBoxContainer titleRow = new() { Name = "FactsTitleRow" };
        titleRow.AddThemeConstantOverride("separation", 6);
        Label title = FactsText(boneSheet.Title, 15, Bones.Ui.Look.Text, "FactsTitle");
        Bones.Ui.Look.MakeStrong(title);
        title.AutowrapMode = TextServer.AutowrapMode.Off;
        title.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        titleRow.AddChild(title);
        Label onTheBone = FactsText("· attachments on the bone", 12, Bones.Ui.Look.Quiet, "AttachmentsOnTheBone");
        onTheBone.VerticalAlignment = VerticalAlignment.Center;
        titleRow.AddChild(onTheBone);
        _factsBody.AddChild(titleRow);

        // Both · Origins · Insertions, and Names ✓.
        HBoxContainer choices = new() { Name = "AttachmentsChoices" };
        choices.AddThemeConstantOverride("separation", 6);
        Bones.Ui.ChoiceRow show = new() { Name = "AttachmentsShow", Fill = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        show.Make(new[]
        {
            ("Both", "Origins and insertions both drawn on the bone"),
            ("Origins", "Only the origins drawn on the bone (red): where the muscles begin"),
            ("Insertions", "Only the insertions drawn on the bone (blue): where the muscles end"),
        }, System.Array.IndexOf(AttachmentShow.All, _attachmentShow));
        show.Chosen += index => SetAttachmentShow(AttachmentShow.All[index]);
        choices.AddChild(show);
        Button names = Switch(_attachmentNamesOn ? "Names ✓" : "Names", "The names beside the bone, joined to their areas: on or off", SetAttachmentNames);
        names.Name = "AttachmentsNames";
        names.SetPressedNoSignal(_attachmentNamesOn);
        names.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
        names.ClipText = false;
        choices.AddChild(names);
        MarginContainer choicesRoom = new() { Name = "AttachmentsChoicesRoom" };
        choicesRoom.AddThemeConstantOverride("margin_top", 8);
        choicesRoom.AddThemeConstantOverride("margin_bottom", 2);
        choicesRoom.AddChild(choices);
        _factsBody.AddChild(choicesRoom);

        // Those facing the view, by role: each a row.
        int number = 0;
        foreach (AttachmentListGroup group in listing.Groups)
        {
            string role = group.Role == FactRoles.Origin ? "Origins" : group.Role == FactRoles.Insertion ? "Insertions" : "NotSaid";
            _factsBody.AddChild(FactsHeading(group.Heading, 10, Bones.Ui.Look.Quiet, "Attach" + role, 6));
            foreach (AttachmentOnBone attachment in group.Rows) _factsBody.AddChild(AttachmentRow(attachment, "AttachRow" + number++));
        }
        if (listing.None.Length > 0) _factsBody.AddChild(FactsText(listing.None, 12, Bones.Ui.Look.Quiet, "AttachNone"));
        if (listing.AwayHeading.Length > 0)
        {
            _factsBody.AddChild(FactsHeading(listing.AwayHeading, 10, Bones.Ui.Look.Quiet, "AttachAway", 6));
            _factsBody.AddChild(FactsText(listing.AwayWords, 12, Bones.Ui.Look.Quiet, "AttachAwayWords"));
        }
        if (listing.ListedHeading.Length > 0)
        {
            _factsBody.AddChild(FactsHeading(listing.ListedHeading, 10, Bones.Ui.Look.Quiet, "AttachListed", 6));
            int listed = 0;
            foreach (string line in listing.ListedLines) _factsBody.AddChild(FactsText(line, 12, Bones.Ui.Look.Quiet, "AttachListed" + listed++));
        }
        if (number > 0)
        {
            Label note = FactsText("A click on a row: that muscle alone, lit; again: all.", 11, Bones.Ui.Look.Quiet, "AttachClickNote");
            MarginContainer noteRoom = new() { Name = "AttachClickNoteRoom" };
            noteRoom.AddThemeConstantOverride("margin_top", 6);
            noteRoom.AddChild(note);
            _factsBody.AddChild(noteRoom);
        }
        string sources = FactSheets.SourcesOf(plan.All.Where(a => !a.Own).Select(a => a.Fact).Distinct().ToList());
        if (sources.Length > 0) _factsBody.AddChild(FactsSources(sources));
    }

    /// <summary>A row of Facts' list: the small key of its role and the muscle's name (where on it, and "yours" for one's own, quieter); lit while that muscle is shown alone.</summary>
    private Control AttachmentRow(AttachmentOnBone attachment, string name)
    {
        bool lit = _attachmentAlone.Equals(attachment.Name, System.StringComparison.OrdinalIgnoreCase);
        PanelContainer row = new() { Name = name, MouseFilter = Control.MouseFilterEnum.Stop, MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            TooltipText = Bones.Ui.Tips.Text(lit ? $"{attachment.Name} is shown alone on the bone: a click shows them all again" : $"Show {attachment.Name} alone on the bone, lit (a click again shows them all)") };
        StyleBoxFlat look = Bones.Ui.Look.Box(lit ? Bones.Ui.Look.Chosen : new Color(0f, 0f, 0f, 0f), 4, 0);
        look.ContentMarginLeft = 4; look.ContentMarginRight = 4; look.ContentMarginTop = 1; look.ContentMarginBottom = 1;
        if (lit)
        {
            look.BorderWidthLeft = 2;
            look.BorderColor = Bones.Ui.Look.Accent;
        }
        row.AddThemeStyleboxOverride("panel", look);
        HBoxContainer inside = new() { Name = "Inside", MouseFilter = Control.MouseFilterEnum.Ignore };
        inside.AddThemeConstantOverride("separation", 7);
        ColorRect key = new()
        {
            Name = "Key", MouseFilter = Control.MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(11f, 11f), SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
            Color = attachment.Role == FactRoles.Origin ? OriginColour : attachment.Role == FactRoles.Insertion ? InsertionColour : AttachmentLayer.NotSaidTint,
        };
        MarginContainer keyRoom = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
        keyRoom.AddThemeConstantOverride("margin_top", 4);
        keyRoom.AddChild(key);
        inside.AddChild(keyRoom);
        // The name, then where on it and whose, quieter; the second part goes under the first when the part is narrow.
        HFlowContainer words = new() { Name = "Words", MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        words.AddThemeConstantOverride("h_separation", 0);
        Label muscle = FactsText(attachment.Name, 13, lit ? Bones.Ui.Look.TextOnChosen : Bones.Ui.Look.Text, "Name");
        muscle.AutowrapMode = TextServer.AutowrapMode.Off;
        muscle.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        muscle.MouseFilter = Control.MouseFilterEnum.Ignore;
        if (lit) Bones.Ui.Look.MakeStrong(muscle);
        words.AddChild(muscle);
        string more = FactAttachments.RowWords(attachment)[attachment.Name.Length..];
        if (more.Length > 0)
        {
            Label aside = FactsText(more, 13, Bones.Ui.Look.Quiet, "Aside");
            aside.AutowrapMode = TextServer.AutowrapMode.Off;
            aside.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
            aside.MouseFilter = Control.MouseFilterEnum.Ignore;
            words.AddChild(aside);
        }
        inside.AddChild(words);
        row.AddChild(inside);
        string muscleName = attachment.Name;
        row.GuiInput += e =>
        {
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }) SetAttachmentAlone(muscleName);
        };
        return row;
    }

    // ---- The strip over the view ------------------------------------------------------------

    private void EnsureAttachStrip()
    {
        if (_attachStrip != null) return;
        _attachStrip = new PanelContainer { Name = "AttachmentsStrip", Visible = false, MouseFilter = Control.MouseFilterEnum.Stop };
        _attachStrip.AddThemeStyleboxOverride("panel", Bones.Ui.Look.Box(Bones.Ui.Look.Panel, 6, 8, Bones.Ui.Look.Accent));
        _attachStrip.TooltipText = Bones.Ui.Tips.Text("Show attachments is on: where the muscles and ligaments attach, from the collection's facts and your own, origins red and insertions blue, hatched: drawn on the bone, not part of it, and never saved with the scan");
        VBoxContainer column = new() { Name = "AttachmentsColumn", MouseFilter = Control.MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 4);
        // Its words flow onto a second line where the view's middle is narrow (both edges open).
        _attachRow = new HFlowContainer { Name = "AttachmentsRow", MouseFilter = Control.MouseFilterEnum.Ignore };
        _attachRow.AddThemeConstantOverride("h_separation", 10);
        _attachRow.AddThemeConstantOverride("v_separation", 6);
        Label title = new() { Name = "AttachmentsTitle", Text = "Attachments", VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        Bones.Ui.Look.FontSize(title, 13);
        Bones.Ui.Look.MakeStrong(title);
        _attachRow.AddChild(title);
        _attachFrom = StripWords("AttachmentsFrom");
        _attachRow.AddChild(_attachFrom);
        _attachCounts = new HBoxContainer { Name = "AttachmentsCounts", MouseFilter = Control.MouseFilterEnum.Ignore };
        _attachCounts.AddThemeConstantOverride("separation", 10);
        _attachRow.AddChild(_attachCounts);
        _attachDrawn = StripWords("AttachmentsDrawn");
        _attachDrawn.Text = "· drawn, not bone";
        _attachRow.AddChild(_attachDrawn);
        _attachRow.AddChild(BannerButton("AttachmentsStop", "×", "Take the attachments off the bone (also the model's menu › Mark › Show attachments)", () => SetAttachments(false)));
        column.AddChild(_attachRow);
        // Why nothing is drawn, when nothing is: under the row, wrapping to the strip's width.
        _attachWhy = StripWords("AttachmentsWhy");
        _attachWhy.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _attachWhy.CustomMinimumSize = new Vector2(1f, 0f);
        column.AddChild(_attachWhy);
        _attachStrip.AddChild(column);
        // Over the view, not laid out with it (as the covered names' strip is).
        _attachStrip.TopLevel = true;
        _attachStrip.ZIndex = 5;
        _viewArea.AddChild(_attachStrip);
    }

    private static Label StripWords(string name)
    {
        Label words = new() { Name = name, VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        words.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
        Bones.Ui.Look.FontSize(words, 13);
        return words;
    }

    private void ShowAttachStrip()
    {
        if (!AttachmentsActive || _attachmentPlan is not { } plan)
        {
            if (_attachStrip != null) _attachStrip.Visible = false;
            return;
        }
        EnsureAttachStrip();
        bool any = plan.Drawn.Count > 0;
        _attachFrom.Text = any ? plan.From : "none drawn on this scan";
        foreach (Node child in _attachCounts.GetChildren())
        {
            _attachCounts.RemoveChild(child);
            child.QueueFree();
        }
        foreach ((string role, string words) in FactAttachments.Counts(plan))
        {
            HBoxContainer count = new() { Name = "Count_" + (role.Length > 0 ? role : "not_said"), MouseFilter = Control.MouseFilterEnum.Ignore };
            count.AddThemeConstantOverride("separation", 5);
            ColorRect key = new() { Name = "Key", Color = AttachmentLayer.TintOf(role), CustomMinimumSize = new Vector2(10f, 10f), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore };
            count.AddChild(key);
            Label label = StripWords("Words");
            label.Text = words;
            label.AddThemeColorOverride("font_color", Bones.Ui.Look.Text);
            count.AddChild(label);
            _attachCounts.AddChild(count);
        }
        _attachCounts.Visible = any;
        _attachDrawn.Visible = any;
        _attachWhy.Text = plan.WhyNone;
        _attachWhy.Visible = !any;
        _attachStrip!.Visible = true;
        PlaceAttachStrip();
    }

    /// <summary>Keep the strip at the top left of the view's open middle, under any strip before it (a tour's, the covered names').</summary>
    private void PlaceAttachStrip()
    {
        if (_attachStrip is not { Visible: true } strip || _viewArea == null) return;
        Rect2 view = _viewArea.GetGlobalRect();
        float width = StripWidth(_attachRow, view);
        if (_attachWhy.Visible) width = Mathf.Max(width, Mathf.Min(StripRoom(view), 420f));
        _attachWhy.CustomMinimumSize = new Vector2(Mathf.Max(1f, width - 18f), 0f);
        Vector2 size = new(width, strip.GetCombinedMinimumSize().Y);
        if (strip.Size != size) strip.Size = size;
        Vector2 at = new(view.Position.X + 24f, view.Position.Y + 14f + StripsAbove(strip));
        if (strip.GlobalPosition != at) strip.GlobalPosition = at;
    }
}
