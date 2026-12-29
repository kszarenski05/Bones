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
/// with its display; "bone with X, Y" the scan with those controls over it,
/// or with its marks and their names ("marks"); for "control Name" every
/// other control and the scan itself, leaving that control alone
/// ("controls X, Y", those together); for "window Name" one of the app's
/// own windows as it stands, or the whole of Bones ("window Bones"). The
/// picture is cropped to the subject and saved as "<name>.png".
/// "--helptopic=<id>" makes one topic's pictures only, "--helppicture=<name>"
/// one picture; "--helpfolder=<folder>" reads topics from another folder.
/// The app quits when done, saying how many were made; any
/// picture that could not be made, or in which anything else showed, is
/// named and makes the run fail. The person's own layout, maps and notes
/// are not used or changed (what a picture needs marked, bookmarked or
/// answered is made in a folder of its own, deleted at the end), and the
/// window is as a student sees it (not in author mode, even when started
/// from the editor), with the details under the scan's name and the hints at
/// the view's foot folded. A recipe's "open" has a part of the window opened, or
/// something made, for its picture once the scan is shown
/// (MainHelpPicturesOpen.cs), and everything is put back after it.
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
        string[] onlyPictures = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--helppicture="))?["--helppicture=".Length..].Split(',') ?? System.Array.Empty<string>();
        List<HelpTopics.Topic> topics = HelpTopics.ReadFolder(HelpFolder()).Where(t => only.Length == 0 || t.Id == only).ToList();
        Directory.CreateDirectory(folder);
        // The help is for students: what they see, never author mode's lines (Bones run from the editor is in author mode).
        _authoringOverride = false;
        // Nothing is asked and no message stands over a picture, and no scan's own file is written.
        _embedAutomatically = false;
        // Marks, results and saved sessions made for a picture go into a folder of their own, never among the person's.
        string scratch = Path.Combine(Path.GetTempPath(), "bones-help-pictures-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(scratch);
        _notesFolderOverride = Path.Combine(scratch, "notes");
        _studyFolderOverride = scratch;
        _studyLoaded = false;
        _sessionSeedOverride = 11;
        _scaleWarnings = true;
        int made = 0;
        List<string> failed = new();
        foreach (HelpTopics.Topic topic in topics)
            foreach (HelpTopics.Picture picture in topic.Pictures)
            {
                if (onlyPictures.Length > 0 && !onlyPictures.Contains(picture.Name)) continue;
                ulong began = Time.GetTicksMsec();
                string problem = await MakeHelpPicture(picture, folder);
                if (problem.Length == 0) made++;
                else failed.Add($"{topic.Id}/{picture.Name}: {problem}");
                GD.Print($"  {topic.Id}/{picture.Name}: {(problem.Length == 0 ? "made" : "failed")} in {(Time.GetTicksMsec() - began) / 1000.0:0.0} s");
            }
        try { Directory.Delete(scratch, recursive: true); } catch (IOException) { }
        foreach (string failure in failed) GD.Print("HELP PICTURE FAILED: " + failure);
        GD.Print($"Help pictures: {made} made in {folder}, {failed.Count} failed, from {topics.Count} topic(s).");
        GetTree().Quit(failed.Count == 0 && topics.Count > 0 ? 0 : 1);
    }

    /// <summary>Make one picture by its recipe. Returns what went wrong, or nothing.</summary>
    private async Task<string> MakeHelpPicture(HelpTopics.Picture picture, string folder)
    {
        bool whole = picture.Scan == HelpTopics.WholeSkeleton;
        if (!whole && _pack?.Specimens.FirstOrDefault(s => s.Id == picture.Scan) == null) return $"there is no scan \"{picture.Scan}\" in the pack";
        // The two texts over the view are folded for every picture: open, they lie over the bone's ends, and a press on either
        // while the pictures are being made would change every picture after it.
        SetDetailsShown(false);
        _helpFold.Folded = true;
        string notOpened = await SetUpForHelpPicture(picture);
        if (whole ? !_mapOnShow : _subject == null) notOpened = "the scan could not be shown";
        else if (notOpened.Length == 0 && _colourMap != ColourMap.None && _mapDrawn == null) notOpened = "its colour map could not be drawn: " + _mapProblem;
        if (notOpened.Length > 0)
        {
            // Whatever did open is put away, so that the next picture starts from a clear window.
            await CloseAfterHelpPicture(picture);
            return notOpened;
        }
        await AtRest();
        if (picture.Subject == "window") return await PictureOfHelpWindow(picture, folder);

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
            Image screen = GetViewport().GetTexture().GetImage();
            Rect2I crop = HelpPictureCrop(picture, screen.GetSize());
            if (crop.Size.X < 8 || crop.Size.Y < 8) return "its subject is not on the screen";
            if (picture.Subject == "bone") crop = OutlineOfBone(screen, crop);
            Image cut = screen.GetRegion(crop);
            // A bone alone fills a picture of one size; with words over it, it is kept as large as they can be read at.
            if (picture.Subject == "bone" && picture.With.Count == 0) cut = FitOnBackground(cut, HelpBonePictureSize);
            if (picture.Subject == "control") cut = WithoutEmptyFoot(cut);
            Error saved = cut.SavePng(Path.Combine(folder, picture.FileName));
            return saved == Error.Ok ? "" : $"it could not be saved ({saved})";
        }
        finally
        {
            ShowAgain(hidden);
            await CloseAfterHelpPicture(picture);
        }
    }

    /// <summary>
    /// Wait until nothing glides any more (the view, the panels over it, the
    /// half beside it), and a moment more for what grows or fades: a fast
    /// computer draws a picture's four frames long before that is over.
    /// </summary>
    private async Task AtRest()
    {
        bool Gliding() => _rig.IsMoving || _viewPanels.Any(p => IsInstanceValid(p) && p.Rig.IsMoving) || _side is { Right: { } right } && right.Rig.IsMoving;
        double until = Now + 6;
        while (Gliding() && Now < until) await Frames(1);
        await ToSignal(GetTree().CreateTimer(0.5), SceneTreeTimer.SignalName.Timeout);
    }

    /// <summary>A window of the app's own as it stands, or the whole of Bones, a little smaller than it is on the screen.</summary>
    private async Task<string> PictureOfHelpWindow(HelpTopics.Picture picture, string folder)
    {
        try
        {
            for (int i = 0; i < 4; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            Image screen = GetViewport().GetTexture().GetImage();
            Rect2I crop = new(Vector2I.Zero, screen.GetSize());
            bool whole = picture.Control == WholeWindow;
            if (!whole)
            {
                if (HelpWindowCalled(picture.Control) is not { } window) return $"the window \"{picture.Control}\" is not open";
                // Its frame reaches out past its content to hold its title; one with no frame ends where its content does.
                Rect2I framed = new(window.Position, window.Size);
                if (!window.Borderless && window.GetThemeStylebox("embedded_border") is StyleBoxFlat frame)
                    framed = framed.GrowIndividual(Mathf.RoundToInt(frame.ExpandMarginLeft), Mathf.RoundToInt(frame.ExpandMarginTop), Mathf.RoundToInt(frame.ExpandMarginRight), Mathf.RoundToInt(frame.ExpandMarginBottom));
                crop = framed.Intersection(crop);
            }
            if (crop.Size.X < 60 || crop.Size.Y < 40) return "its window is not on the screen";
            Image cut = screen.GetRegion(crop);
            if (whole) cut.Resize(HelpWholeWidth, Mathf.RoundToInt(HelpWholeWidth * (float)cut.GetHeight() / cut.GetWidth()), Image.Interpolation.Lanczos);
            Error saved = cut.SavePng(Path.Combine(folder, picture.FileName));
            return saved == Error.Ok ? "" : $"it could not be saved ({saved})";
        }
        finally
        {
            await CloseAfterHelpPicture(picture);
        }
    }

    /// <summary>What a recipe calls the whole of the app's window.</summary>
    private const string WholeWindow = "Bones";
    /// <summary>A picture of the whole window is this wide.</summary>
    private const int HelpWholeWidth = 1280;

    private Window? HelpWindowCalled(string name) => EveryNodeUnder(this).OfType<Window>().FirstOrDefault(w => w.Name == name && w.Visible);

    /// <summary>Show the recipe's scan with its display set, turned to its view, and wait for any colour map.</summary>
    private async Task<string> SetUpForHelpPicture(HelpTopics.Picture picture)
    {
        ResetDisplay();
        UseDisplayWords(picture.Display.Where(w => w != "none"));
        if (picture.Scan == HelpTopics.WholeSkeleton)
        {
            ShowWholeSkeleton();
            await Until(() => _mapOnShow && !ScanIsLoading, 60);
            await ViewSettled();
            return await OpenForHelpPicture(picture);
        }
        if (_mapOnShow || _specimenOnShow?.Id != picture.Scan) SelectInList(picture.Scan);
        else ShowSpecimen(picture.Scan);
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
            case "closer": _rig.OrbitBy(new Vector2(200f, 60f)); _rig.ZoomBy(0.22f); break;
            // As the turn buttons give them.
            case "left": _rig.TurnBy(quarter, 0f, 0f); break;
            case "right": _rig.TurnBy(-quarter, 0f, 0f); break;
            case "up": _rig.TurnBy(0f, quarter, 0f); break;
            case "down": _rig.TurnBy(0f, -quarter, 0f); break;
            case "back": _rig.TurnBy(Mathf.Pi, 0f, 0f); break;
        }
        await ViewSettled();
        if (picture.Subject == "bone" && !picture.View.StartsWith("close")) await FillViewWithBone();
        return await OpenForHelpPicture(picture);
    }

    /// <summary>The control a recipe names, anywhere in the window's controls.</summary>
    private Control? HelpPictureControl(string name) =>
        // A name used twice (the bar's Bookmarks, and the panel's) has what it is in before it: "LeftPages/Bookmarks".
        name.Contains('/') ? NamedControl(name)
        : GetNodeOrNull<CanvasLayer>("Interface")?.FindChild(name, recursive: true, owned: false) as Control
        ?? EveryNodeUnder(this).OfType<Control>().FirstOrDefault(c => c.Name == name && c.IsVisibleInTree());

    /// <summary>The controls a recipe names besides its subject: over a bone, or beside a control. "marks" is the names of the marks, drawn over the bone.</summary>
    private List<Control> HelpPictureOthers(HelpTopics.Picture picture, out string notFound)
    {
        notFound = "";
        List<Control> others = new();
        foreach (string name in picture.With)
            if (name == "marks") others.Add(_labels);
            else if (HelpPictureControl(name) is { } control) others.Add(control);
            else notFound = $"there is no control called \"{name}\"";
        return others;
    }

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
        List<Control> others = HelpPictureOthers(picture, out notFound);
        if (notFound.Length > 0) return hidden;
        if (!picture.With.Contains("marks")) Hide3D(_annotationLayer);
        // The whole skeleton's key and card stand over the view by themselves, on no layer.
        foreach (Control? own in new Control?[] { _wholeLegend, _mapCard })
            if (own is { Visible: true } && own.Name != picture.Control)
            {
                own.Visible = false;
                hidden.Items.Add(own);
            }
        if (picture.Subject == "bone")
        {
            if (others.Count > 0) HideRest(hidden, layer, others);
            else if (layer.Visible)
            {
                layer.Visible = false;
                hidden.Interface = layer;
            }
            // The grid is behind the bone, on a layer of its own; the rest of what is drawn on other layers (a lesson's card) goes.
            return hidden;
        }
        Control? subject = HelpPictureControl(picture.Control);
        if (subject == null)
        {
            notFound = $"there is no control called \"{picture.Control}\"";
            return hidden;
        }
        // A lesson's card and the whole skeleton's stand over the view: what is under them goes.
        if (_tutorialLayer != null && _tutorialLayer.IsAncestorOf(subject) || subject == _mapCard)
        {
            Hide3D(_subject);
            layer.Visible = false;
            hidden.Interface = layer;
        }
        // There, in a menu or in a window of the app's own, it stands alone as it is.
        if (!layer.IsAncestorOf(subject)) return hidden;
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
        others.Insert(0, subject);
        HideRest(hidden, layer, others);
        return hidden;
    }

    /// <summary>Hide every control but these, what they hold and what holds them; the containers they sit in stay, but draw nothing of their own over the picture.</summary>
    private static void HideRest(HiddenForPicture hidden, CanvasLayer layer, List<Control> kept)
    {
        foreach (CanvasItem item in EveryCanvasItem(layer).ToList())
        {
            if (!item.Visible || kept.Any(k => item == k || item.IsAncestorOf(k) || k.IsAncestorOf(item))) continue;
            item.Visible = false;
            hidden.Items.Add(item);
        }
        foreach (CanvasItem above in kept.SelectMany(k => AncestorsOf(k, layer)).OfType<CanvasItem>().Distinct())
        {
            if (above is not (PanelContainer or Panel) || kept.Contains(above)) continue;
            hidden.Faded.Add((above, above.SelfModulate));
            above.SelfModulate = new Color(1f, 1f, 1f, 0f);
        }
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
        if (_annotationLayer.IsVisibleInTree() && !picture.With.Contains("marks")) showing.Add("the features");
        List<Control> others = HelpPictureOthers(picture, out _);
        if (picture.Subject == "bone")
        {
            if (others.Count == 0 && layer.Visible) showing.Add("the window's controls");
            if (_subject == null || !_subject.IsVisibleInTree()) showing.Add("not the scan");
            if (others.Count > 0)
                showing.AddRange(EveryCanvasItem(layer).Where(i => i.IsVisibleInTree() && !DrawsNothing(i) && !others.Any(k => i == k || i.IsAncestorOf(k) || k.IsAncestorOf(i))).Select(i => i.Name.ToString()));
            showing.AddRange(others.Where(o => o != _labels && !o.IsVisibleInTree()).Select(o => $"not {o.Name}"));
            return showing;
        }
        Control? subject = HelpPictureControl(picture.Control);
        if (subject == null || !subject.IsVisibleInTree()) showing.Add("not the control");
        if (subject != null && !layer.IsAncestorOf(subject)) return showing;
        if (_subject != null && _subject.IsVisibleInTree()) showing.Add("the scan");
        foreach (CanvasItem item in EveryCanvasItem(layer))
        {
            if (subject == null || !item.IsVisibleInTree() || DrawsNothing(item) || item == subject || item.IsAncestorOf(subject) || subject.IsAncestorOf(item)) continue;
            if (others.Any(k => item == k || item.IsAncestorOf(k) || k.IsAncestorOf(item))) continue;
            showing.Add(item.Name);
        }
        foreach (Window window in GetTree().Root.GetChildren().OfType<Window>().Concat(FindChildren("*", "Window", true, false).OfType<Window>()))
            if (window.Visible) showing.Add(window.Name);
        return showing;
    }

    /// <summary>A container that only lays out what it holds: nothing of it can be seen (what it holds is looked at by itself).</summary>
    private static bool DrawsNothing(CanvasItem item) => item is BoxContainer or MarginContainer or CenterContainer or GridContainer or FlowContainer || item.GetType() == typeof(Control);

    /// <summary>
    /// Come so close, or go so far, that all of the bone is seen and fills
    /// most of the view, however it is turned: a long bone would be cut at the
    /// title line otherwise, and one seen from its end be small.
    /// </summary>
    private async Task FillViewWithBone()
    {
        const float wanted = 0.9f;
        List<Vector3> points = new();
        foreach (MeshInstance3D mesh in _meshes.Where(m => IsInstanceValid(m) && m.Mesh != null))
        {
            Vector3[] all = mesh.Mesh.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            for (int i = 0; i < all.Length; i += System.Math.Max(1, all.Length / 3000)) points.Add(mesh.GlobalTransform * all[i]);
        }
        if (points.Count == 0) return;
        Rect2 room = _viewArea.GetGlobalRect();
        Vector2 middle = room.GetCenter();
        for (int tries = 0; tries < 6; tries++)
        {
            // How much of the way from the middle of the view to its edge the bone reaches, on whichever side it reaches furthest.
            float share = 0f;
            foreach (Vector3 point in points)
            {
                Vector2 at = (_rig.Camera.UnprojectPosition(point) - middle).Abs();
                share = Mathf.Max(share, Mathf.Max(at.X / (room.Size.X * 0.5f), at.Y / (room.Size.Y * 0.5f)));
            }
            if (Mathf.Abs(share - wanted) < 0.02f) return;
            _rig.ZoomBy(share / wanted);
            await ViewSettled();
        }
    }

    /// <summary>Where to cut the picture from the window: round the bone as seen, or round the control, with a margin.</summary>
    private Rect2I HelpPictureCrop(HelpTopics.Picture picture, Vector2I size)
    {
        Rect2 around;
        // With words or controls over the bone, all of the view: what is drawn on it is found by OutlineOfBone.
        if (picture.Subject == "bone" && picture.With.Count > 0)
        {
            around = _viewArea.GetGlobalRect();
        }
        else if (picture.Subject == "bone" && _subject != null)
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
            around = control.GetGlobalRect();
            foreach (Control other in HelpPictureOthers(picture, out _)) around = around.Merge(other.GetGlobalRect());
            around = around.Grow(8f);
            // A control in a scrolling column is seen only within the column's frame.
            foreach (ScrollContainer scroll in AncestorsOf(control, GetNode<CanvasLayer>("Interface")).OfType<ScrollContainer>())
                around = around.Intersection(scroll.GetGlobalRect().Grow(8f));
            // One in a window of the app's own is where that window stands.
            if (control.GetWindow() is { } own && own != GetWindow()) around.Position += own.Position;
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

    /// <summary>A panel's picture without the empty part under what it holds (rows of pixels all alike), so that its words are larger beside the topic's.</summary>
    private static Image WithoutEmptyFoot(Image picture)
    {
        const int kept = 14, frame = 12;
        int width = picture.GetWidth(), height = picture.GetHeight(), last = height - frame;
        bool Alike(int row)
        {
            for (int x = 0; x < width; x += 2)
                if (!picture.GetPixel(x, row).IsEqualApprox(picture.GetPixel(x, last))) return false;
            return true;
        }
        int foot = last;
        while (foot > 0 && Alike(foot - 1)) foot--;
        return last - foot < 60 ? picture : picture.GetRegion(new Rect2I(0, 0, width, foot + kept));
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
