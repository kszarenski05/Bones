// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Godot;

namespace Bones;

/// <summary>
/// The help's pictures (R-61), made by the app itself so that they can be
/// made again whenever the app changes: "-- --helppictures=<folder>" reads
/// every topic in the help folder and follows each picture's recipe (core
/// HelpTopics): the scan shown, the display set, the view turned, and then
/// everything but the picture's subject hidden: for "bone" the whole of the
/// window's controls, the features and their names, leaving the scan alone
/// with its display; for "control Name" every other control and the scan
/// itself, leaving that control alone. The picture is cropped to the
/// subject and saved as "<name>.png". "--helptopic=<id>" makes one topic's
/// pictures only; "--helpfolder=<folder>" reads topics from another folder.
/// The app quits when done, saying how many were made; any
/// picture that could not be made, or in which anything else showed, is
/// named and makes the run fail. The person's own layout, maps and notes
/// are not used or changed, and the window is as a student sees it (not
/// in author mode, even when started from the editor). A recipe's "open"
/// has a part of the window opened for its picture once the scan is shown
/// (Facts, the attachments, the planner's Beyond names) and closed after.
/// </summary>
public partial class Main
{
    /// <summary>The help's topics, shipped with the app ("--helpfolder=<folder>" reads others, for trying a recipe).</summary>
    private static string HelpFolder() =>
        OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--helpfolder="))?["--helpfolder=".Length..] ?? ProjectSettings.GlobalizePath("res://help");

    /// <summary>A scan picture is fitted into this size, on the view's background.</summary>
    private static readonly Vector2I HelpBonePictureSize = new(800, 600);

    /// <summary>What was hidden for a help picture, to be shown again after.</summary>
    private sealed class HiddenForPicture
    {
        public readonly List<CanvasItem> Items = new();
        public readonly List<(CanvasItem Item, Color Was)> Faded = new();
        public readonly List<Node3D> Parts = new();
        public CanvasLayer? Interface;
        /// <summary>Parts of the right edge opened or folded for the picture, and whether the right edge was folded.</summary>
        public readonly List<(Bones.Ui.Part Part, bool WasOpen)> RightParts = new();
        public bool? RightWasCollapsed;
    }

    private async void MakeHelpPictures()
    {
        string folder = OS.GetCmdlineUserArgs().First(a => a.StartsWith("--helppictures="))["--helppictures=".Length..];
        string only = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--helptopic="))?["--helptopic=".Length..] ?? "";
        List<HelpTopics.Topic> topics = HelpTopics.ReadFolder(HelpFolder()).Where(t => only.Length == 0 || t.Id == only).ToList();
        Directory.CreateDirectory(folder);
        // The help is for students: what they see, never author mode's lines (Bones run from the editor is in author mode).
        _authoringOverride = false;
        int made = 0;
        List<string> failed = new();
        foreach (HelpTopics.Topic topic in topics)
            foreach (HelpTopics.Picture picture in topic.Pictures)
            {
                string problem = await MakeHelpPicture(picture, folder);
                if (problem.Length == 0) made++;
                else failed.Add($"{topic.Id}/{picture.Name}: {problem}");
            }
        foreach (string failure in failed) GD.Print("HELP PICTURE FAILED: " + failure);
        GD.Print($"Help pictures: {made} made in {folder}, {failed.Count} failed, from {topics.Count} topic(s).");
        GetTree().Quit(failed.Count == 0 && topics.Count > 0 ? 0 : 1);
    }

    /// <summary>Make one picture by its recipe. Returns what went wrong, or nothing.</summary>
    private async Task<string> MakeHelpPicture(HelpTopics.Picture picture, string folder)
    {
        if (_pack?.Specimens.FirstOrDefault(s => s.Id == picture.Scan) == null) return $"there is no scan \"{picture.Scan}\" in the pack";
        await SetUpForHelpPicture(picture);
        if (_specimenOnShow?.Id != picture.Scan || _subject == null) return "the scan could not be shown";
        if (_colourMap != ColourMap.None && _mapDrawn == null) return "its colour map could not be drawn: " + _mapProblem;

        HiddenForPicture hidden = HideAllButSubject(picture, out string notFound);
        try
        {
            if (notFound.Length > 0) return notFound;
            // A control in a scrolling column taller than the window is pictured from its top: once the rest is hidden, it is scrolled there.
            if (picture.Subject == "control" && HelpPictureControl(picture.Control) is { } inColumn)
            {
                await Frames(1);
                foreach (ScrollContainer scroll in AncestorsOf(inColumn, GetNode<CanvasLayer>("Interface")).OfType<ScrollContainer>())
                    scroll.ScrollVertical = Mathf.Max(0, Mathf.RoundToInt(inColumn.GlobalPosition.Y - scroll.GlobalPosition.Y + scroll.ScrollVertical) - 4);
            }
            for (int i = 0; i < 4; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            List<string> showing = ShowingBesidesSubject(picture);
            if (showing.Count > 0) return "something else showed: " + string.Join(", ", showing.Take(6));
            Image whole = GetViewport().GetTexture().GetImage();
            Rect2I crop = HelpPictureCrop(picture, whole.GetSize());
            if (crop.Size.X < 8 || crop.Size.Y < 8) return "its subject is not on the screen";
            if (picture.Subject == "bone") crop = OutlineOfBone(whole, crop);
            Image cut = whole.GetRegion(crop);
            if (picture.Subject == "bone") cut = FitOnBackground(cut, HelpBonePictureSize);
            Error saved = cut.SavePng(Path.Combine(folder, picture.FileName));
            return saved == Error.Ok ? "" : $"it could not be saved ({saved})";
        }
        finally
        {
            ShowAgain(hidden);
            CloseAfterHelpPicture(picture.Open);
            ResetDisplay();
        }
    }

    /// <summary>Show the recipe's scan with its display set, turned to its view, and wait for any colour map.</summary>
    private async Task SetUpForHelpPicture(HelpTopics.Picture picture)
    {
        ResetDisplay();
        UseDisplayWords(picture.Display.Where(w => w != "none"));
        ShowSpecimen(picture.Scan);
        await ScanShown();
        for (int i = 0; i < 60 * 300 && _colourMap != ColourMap.None && _mapDrawn == null && _mapProblem.Length == 0; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        _rig.ResetView(snap: true);
        await Frames(2);
        const float quarter = Mathf.Pi * 0.5f;
        switch (picture.View)
        {
            case "turned": _rig.OrbitBy(new Vector2(200f, 60f)); break;
            case "close": _rig.OrbitBy(new Vector2(200f, 60f)); _rig.ZoomBy(0.5f); break;
            // As the turn buttons give them.
            case "left": _rig.TurnBy(quarter, 0f, 0f); break;
            case "right": _rig.TurnBy(-quarter, 0f, 0f); break;
            case "up": _rig.TurnBy(0f, quarter, 0f); break;
            case "down": _rig.TurnBy(0f, -quarter, 0f); break;
            case "back": _rig.TurnBy(Mathf.Pi, 0f, 0f); break;
        }
        await ViewSettled();
        await OpenForHelpPicture(picture.Open);
    }

    /// <summary>What the left edge showed before a picture opened the planner, to be put back after.</summary>
    private (int Page, bool Collapsed)? _helpLeftWas;

    /// <summary>The planner's column kept at its width for a picture, and how it was before.</summary>
    private (Control Column, Control.SizeFlags Flags, Vector2 Least)? _helpPinned;

    /// <summary>The mark chosen and whether the right edge was folded before a picture opened Facts, to be put back after.</summary>
    private (string Selected, bool Collapsed)? _helpFactsWas;

    /// <summary>
    /// Open what a recipe names for its picture, the scan being shown: "facts",
    /// the Facts part on the bone (no mark chosen), at the top of the right
    /// edge; "attachments", Show attachments on; "beyond-names", Plan a
    /// session… with its Beyond names group unfolded and its counts done.
    /// </summary>
    private async Task OpenForHelpPicture(string open)
    {
        switch (open)
        {
            case "facts":
                _helpFactsWas = (_modelPanel.SelectedId, _rightDock.Collapsed);
                _modelPanel.Select("");
                ShowFactsPart();
                await Frames(3);
                break;
            case "attachments":
                SetAttachments(true);
                await Frames(3);
                break;
            case "beyond-names":
                _helpLeftWas = (_leftPage, _leftDock.Collapsed);
                OpenPlan();
                _planBeyondOpen = true;
                ShowPlanBeyond();
                await Frames(2);
                for (int i = 0; i < 60 * 120 && (_planCounting != null || _planCountDue); i++) await Frames(1);
                // The column scrolled to the group, as a person unfolding it sees it.
                Control? group = _planAskScroll.FindChild("BeyondNames", true, false) as Control;
                if (group != null) _planAskScroll.ScrollVertical = Mathf.Max(0, Mathf.RoundToInt(group.GlobalPosition.Y - _planAskScroll.GlobalPosition.Y + _planAskScroll.ScrollVertical) - 4);
                // Its column kept at the width it has among the planner's four, so that it does not widen over the window when the others are hidden.
                if (AncestorsOf(_planBeyondBody, this).OfType<Control>().FirstOrDefault(c => c.GetParent() is HBoxContainer row && row.GetChildren().OfType<Control>().Count(o => o.Visible) > 1) is { } column)
                {
                    _helpPinned = (column, column.SizeFlagsHorizontal, column.CustomMinimumSize);
                    column.CustomMinimumSize = new Vector2(column.Size.X, column.CustomMinimumSize.Y);
                    column.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
                }
                await Frames(3);
                break;
        }
    }

    /// <summary>Close what <see cref="OpenForHelpPicture"/> opened, the window as it was.</summary>
    private void CloseAfterHelpPicture(string open)
    {
        switch (open)
        {
            case "facts":
                if (_helpFactsWas is { } facts)
                {
                    if (facts.Selected.Length > 0) _modelPanel.Select(facts.Selected);
                    if (facts.Collapsed != _rightDock.Collapsed)
                    {
                        _rightDock.Collapsed = facts.Collapsed;
                        WindowChanged();
                    }
                }
                _helpFactsWas = null;
                break;
            case "attachments":
                SetAttachments(false);
                break;
            case "beyond-names":
                if (_helpPinned is { } pinned && IsInstanceValid(pinned.Column))
                {
                    pinned.Column.SizeFlagsHorizontal = pinned.Flags;
                    pinned.Column.CustomMinimumSize = pinned.Least;
                }
                _helpPinned = null;
                _planBeyondOpen = false;
                ShowPlanBeyond();
                ClosePlan();
                if (_helpLeftWas is { } was)
                {
                    _leftPage = was.Page;
                    _leftDock.Collapsed = was.Collapsed;
                    ApplyLeftPage();
                    WindowChanged();
                }
                _helpLeftWas = null;
                break;
        }
    }

    /// <summary>The control a recipe names, anywhere in the window's controls.</summary>
    private Control? HelpPictureControl(string name) =>
        GetNodeOrNull<CanvasLayer>("Interface")?.FindChild(name, recursive: true, owned: false) as Control;

    /// <summary>
    /// Hide everything but the picture's subject: for a bone, the window's
    /// controls and the features drawn on it; for a control, every other
    /// control (its own parts and the containers it sits in stay) and the scan.
    /// </summary>
    private HiddenForPicture HideAllButSubject(HelpTopics.Picture picture, out string notFound)
    {
        notFound = "";
        HiddenForPicture hidden = new();
        CanvasLayer layer = GetNode<CanvasLayer>("Interface");
        void Hide3D(Node3D? part)
        {
            if (part == null || !part.Visible) return;
            part.Visible = false;
            hidden.Parts.Add(part);
        }
        Hide3D(_annotationLayer);
        if (picture.Subject == "bone")
        {
            if (layer.Visible)
            {
                layer.Visible = false;
                hidden.Interface = layer;
            }
            return hidden;
        }
        Control? subject = HelpPictureControl(picture.Control);
        if (subject == null)
        {
            notFound = $"there is no control called \"{picture.Control}\"";
            return hidden;
        }
        Hide3D(_subject);
        // A control in a folded part of the right edge is brought out (the turn buttons, in Turning); the colour map's key on the view
        // shows only while the one in the Display part cannot be seen, so that part is folded for its picture (B3).
        foreach (Bones.Ui.Part part in AncestorsOf(subject, layer).OfType<Bones.Ui.Part>().Where(p => !p.Open))
        {
            hidden.RightParts.Add((part, false));
            part.Open = true;
        }
        if (_rightDock.IsAncestorOf(subject) && _rightDock.Collapsed)
        {
            hidden.RightWasCollapsed = true;
            _rightDock.Collapsed = false;
        }
        if (subject == _mapLegend && _displayPart.Open)
        {
            hidden.RightParts.Add((_displayPart, true));
            _displayPart.Open = false;
            PollPanelKey();
        }
        foreach (CanvasItem item in EveryCanvasItem(layer))
        {
            if (!item.Visible || item == subject || item.IsAncestorOf(subject) || subject.IsAncestorOf(item)) continue;
            item.Visible = false;
            hidden.Items.Add(item);
        }
        // The containers it sits in stay, but draw nothing of their own over the picture.
        foreach (CanvasItem above in AncestorsOf(subject, layer).OfType<CanvasItem>())
        {
            if (above is not (PanelContainer or Panel)) continue;
            hidden.Faded.Add((above, above.SelfModulate));
            above.SelfModulate = new Color(1f, 1f, 1f, 0f);
        }
        return hidden;
    }

    private static IEnumerable<Node> AncestorsOf(Node node, Node upTo)
    {
        for (Node? at = node.GetParent(); at != null && at != upTo; at = at.GetParent()) yield return at;
    }

    private static IEnumerable<CanvasItem> EveryCanvasItem(Node under)
    {
        foreach (Node child in under.GetChildren())
        {
            if (child is Window) continue;
            if (child is CanvasItem item) yield return item;
            foreach (CanvasItem inner in EveryCanvasItem(child)) yield return inner;
        }
    }

    private void ShowAgain(HiddenForPicture hidden)
    {
        foreach (CanvasItem item in hidden.Items)
            if (GodotObject.IsInstanceValid(item)) item.Visible = true;
        foreach ((CanvasItem item, Color was) in hidden.Faded)
            if (GodotObject.IsInstanceValid(item)) item.SelfModulate = was;
        foreach (Node3D part in hidden.Parts)
            if (GodotObject.IsInstanceValid(part)) part.Visible = true;
        if (hidden.Interface != null) hidden.Interface.Visible = true;
        foreach ((Bones.Ui.Part part, bool wasOpen) in hidden.RightParts) part.Open = wasOpen;
        if (hidden.RightWasCollapsed == true) _rightDock.Collapsed = true;
    }

    /// <summary>What can be seen besides the picture's subject (for the check that each picture shows its subject alone).</summary>
    private List<string> ShowingBesidesSubject(HelpTopics.Picture picture)
    {
        List<string> showing = new();
        CanvasLayer layer = GetNode<CanvasLayer>("Interface");
        if (_annotationLayer.IsVisibleInTree()) showing.Add("the features");
        if (picture.Subject == "bone")
        {
            if (layer.Visible) showing.Add("the window's controls");
            if (_subject == null || !_subject.IsVisibleInTree()) showing.Add("not the scan");
            return showing;
        }
        Control? subject = HelpPictureControl(picture.Control);
        if (subject == null || !subject.IsVisibleInTree()) showing.Add("not the control");
        if (_subject != null && _subject.IsVisibleInTree()) showing.Add("the scan");
        foreach (CanvasItem item in EveryCanvasItem(layer))
        {
            if (subject == null || !item.IsVisibleInTree() || item == subject || item.IsAncestorOf(subject) || subject.IsAncestorOf(item)) continue;
            showing.Add(item.Name);
        }
        foreach (Window window in GetTree().Root.GetChildren().OfType<Window>().Concat(FindChildren("*", "Window", true, false).OfType<Window>()))
            if (window.Visible) showing.Add(window.Name);
        return showing;
    }

    /// <summary>Where to cut the picture from the window: round the bone as seen, or round the control, with a margin.</summary>
    private Rect2I HelpPictureCrop(HelpTopics.Picture picture, Vector2I size)
    {
        Rect2 around;
        if (picture.Subject == "bone" && _subject != null)
        {
            Aabb box = SubjectBox();
            List<Vector2> seen = new();
            for (int corner = 0; corner < 8; corner++) seen.Add(_rig.Camera.UnprojectPosition(box.GetEndpoint(corner)));
            Vector2 low = new(seen.Min(p => p.X), seen.Min(p => p.Y)), high = new(seen.Max(p => p.X), seen.Max(p => p.Y));
            around = new Rect2(low, high - low);
            around = around.Grow(Mathf.Max(around.Size.X, around.Size.Y) * 0.04f);
        }
        else if (HelpPictureControl(picture.Control) is { } control)
        {
            around = control.GetGlobalRect().Grow(8f);
            // A control in a scrolling column is seen only within the column's frame.
            foreach (ScrollContainer scroll in AncestorsOf(control, GetNode<CanvasLayer>("Interface")).OfType<ScrollContainer>())
                around = around.Intersection(scroll.GetGlobalRect().Grow(8f));
        }
        else
        {
            return new Rect2I();
        }
        Rect2 window = new(Vector2.Zero, size);
        Rect2 inside = around.Intersection(window);
        return new Rect2I((Vector2I)inside.Position.Floor(), (Vector2I)inside.Size.Ceil());
    }

    /// <summary>
    /// Within the box round the bone as seen, the part of the picture the bone
    /// is actually drawn on (where it differs from the background, which is
    /// all that shows besides it), with a margin: so that the bone fills the
    /// picture however it is turned.
    /// </summary>
    private static Rect2I OutlineOfBone(Image whole, Rect2I within)
    {
        Color background = whole.GetPixel(0, 0);
        int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1;
        for (int y = within.Position.Y; y < within.End.Y; y += 2)
            for (int x = within.Position.X; x < within.End.X; x += 2)
            {
                Color c = whole.GetPixel(x, y);
                if (Mathf.Abs(c.R - background.R) + Mathf.Abs(c.G - background.G) + Mathf.Abs(c.B - background.B) < 0.06f) continue;
                left = Mathf.Min(left, x); right = Mathf.Max(right, x);
                top = Mathf.Min(top, y); bottom = Mathf.Max(bottom, y);
            }
        if (right < 0) return within;
        int margin = Mathf.RoundToInt(Mathf.Max(right - left, bottom - top) * 0.05f) + 4;
        Rect2I tight = new(left - margin, top - margin, right - left + 2 * margin, bottom - top + 2 * margin);
        return tight.Intersection(new Rect2I(Vector2I.Zero, whole.GetSize()));
    }

    /// <summary>The box round every part of the scan on show, in the world.</summary>
    private Aabb SubjectBox()
    {
        Aabb? box = null;
        foreach (MeshInstance3D mesh in _meshes)
        {
            if (!IsInstanceValid(mesh)) continue;
            Aabb part = mesh.GlobalTransform * mesh.GetAabb();
            box = box is { } so ? so.Merge(part) : part;
        }
        return box ?? new Aabb(Vector3.Zero, Vector3.One);
    }

    /// <summary>A picture fitted inside a size, kept to its shape, in the middle of the view's own background.</summary>
    private Image FitOnBackground(Image picture, Vector2I size)
    {
        Vector2I from = picture.GetSize();
        float scale = Mathf.Min((float)size.X / from.X, (float)size.Y / from.Y);
        Vector2I to = new(Mathf.Max(1, Mathf.RoundToInt(from.X * scale)), Mathf.Max(1, Mathf.RoundToInt(from.Y * scale)));
        Image resized = (Image)picture.Duplicate();
        resized.Resize(to.X, to.Y, Image.Interpolation.Lanczos);
        Image framed = Image.CreateEmpty(size.X, size.Y, false, resized.GetFormat());
        // The view's background where nothing is drawn: the colour at the picture's corner.
        framed.Fill(picture.GetPixel(0, 0));
        framed.BlitRect(resized, new Rect2I(Vector2I.Zero, to), (size - to) / 2);
        return framed;
    }

    /// <summary>For the self-test: hide all but a recipe's subject, say what else still shows, and show everything again. True when nothing else showed.</summary>
    private bool HelpRecipeHidesTheRest(HelpTopics.Picture picture, out string what)
    {
        HiddenForPicture hidden = HideAllButSubject(picture, out string notFound);
        List<string> showing = ShowingBesidesSubject(picture);
        ShowAgain(hidden);
        what = notFound.Length > 0 ? notFound : string.Join(", ", showing);
        return notFound.Length == 0 && showing.Count == 0;
    }
}
