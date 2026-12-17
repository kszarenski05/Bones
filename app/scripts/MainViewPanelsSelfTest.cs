// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Bones.Model;
using Bones.Ui;
using Bones.View;
using Godot;

namespace Bones;

/// <summary>
/// The self-test of the view panels' first step (VP-1, to the approved P1
/// page, D-221): opening a panel from the view as it is and from another
/// side, what it draws and when, turning and zooming it by hand without
/// touching the main view, its link, the limit and its word, arranging,
/// its own menu, renaming, looking from a side, swapping with the main
/// view, moving and resizing it, its keys, and the panels closing when
/// another scan opens. Then the second step (VP-2, <see cref="ViewPanelMarksSelfTest"/>):
/// marks and measurements drawn, placed, picked, moved and taken back in a
/// panel, one set with the main view's; and a right-click on the bone in a
/// panel (BN, D-227, <see cref="ViewPanelSpotSelfTest"/>): This spot and
/// Add here heading the panel's menu, acting in that panel. Then another
/// scan in a panel (VP-3a, <see cref="ViewPanelOtherScanSelfTest"/>), and
/// a panel's own Display (VP-3c, <see cref="ViewPanelDisplaySelfTest"/>), and
/// the panels kept (VP-4, <see cref="ViewPanelKeptSelfTest"/>). Run in the
/// model part, with a scan on show; it ends with another scan on show and
/// no panel open.
/// </summary>
public partial class Main
{
    private async Task ViewPanelsSelfTest(System.Action<string, bool> Check)
    {
        // Run alone, the features placed in a panel go to a folder of the test's own, never into the pack or the person's notes:
        // the scan is shown after this, so that its features are kept there (the model part has set its own already).
        bool alone = _notesFolderOverride == null;
        string notes = Path.Combine(Path.GetTempPath(), "bones-selftest-viewpanels-" + System.Guid.NewGuid().ToString("N"));
        if (alone)
        {
            _authoringOverride = false;
            _notesFolderOverride = notes;
        }
        try
        {
            await ViewPanelsSelfTestBody(Check, alone);
        }
        finally
        {
            if (alone)
            {
                _authoringOverride = null;
                _notesFolderOverride = null;
                try { if (Directory.Exists(notes)) Directory.Delete(notes, recursive: true); } catch (System.Exception) { }
            }
        }
    }

    private async Task ViewPanelsSelfTestBody(System.Action<string, bool> Check, bool alone)
    {
        if ((_subject == null || _specimenOnShow == null || alone) && _pack?.Specimens.FirstOrDefault(s => !_pack.IsOwn(s) && s.Id != _specimenOnShow?.Id && File.Exists(ScanFileOf(_pack, s))) is { } any)
        {
            SelectInList(any.Id);
            await ScanShown();
        }
        if (_subject == null)
        {
            Check("view panels: a scan is on show to open panels on", false);
            return;
        }
        CloseEveryViewPanel();
        _rig.ResetView(snap: true);
        await Frames(4);
        Rect2 Room() => new(Vector2.Zero, _viewPanelLayer.Size);
        bool Inside(ViewPanel panel) => Room().Grow(0.5f).Encloses(new Rect2(panel.Position, panel.Size));
        bool Apart(IReadOnlyList<ViewPanel> panels) =>
            panels.All(a => panels.All(b => a == b || !new Rect2(a.Position, a.Size).Grow(-0.5f).Intersects(new Rect2(b.Position, b.Size).Grow(-0.5f))));
        async Task Settled()
        {
            for (int i = 0; i < 300 && (_rig.IsMoving || _viewPanels.Any(p => p.Rig.IsMoving)); i++) await Frames(1);
            await Frames(2);
        }

        // ---- The model's menu › View: the view panels first (P1-menu).
        _bar.FillAll();
        IReadOnlyList<BarLine> view = _bar.LinesOf(MenuView);
        Check("view panels: the model's menu › View opens with them as P1-menu: New view panel: this view (Ctrl+Alt+N), from another side, Arrange, Close every view panel; the last two greyed with none open",
            view.Take(5).Select(l => l.Text).SequenceEqual(new[] { "View panels", "New view panel: this view", "New view panel from another side", "Arrange the view panels", "Close every view panel" })
            && view[1] is { Key: "Ctrl+Alt+N", Disabled: false } && view[2] is { Kind: LineKind.Sub } side && side.SubMenu == _panelSidesMenu
            && view[3] is { Kind: LineKind.Sub, Disabled: true } && view[4].Disabled);

        // ---- New view panel: this view.
        BarChosen(BarNewPanel);
        await Frames(4);
        ViewPanel? first = _viewPanels.Count == 1 ? _viewPanels[0] : null;
        Check("view panels: New view panel: this view opens one over the model view, named View 1, in use, inside the view, looking from where the main view looks",
            first != null && first.Title == "View 1" && first.InUse && Inside(first) && first.Rig.Orientation.AngleTo(_rig.Orientation) < 1e-3f
            && Mathf.IsEqualApprox(first.Rig.Distance, _rig.Distance, _rig.Distance * 1e-4f) && first.Rig.Pivot.DistanceTo(_rig.Pivot) < _subjectRadius * 1e-4f);
        if (first == null) return;
        int markMeshes = DrawnMeshes(_annotationLayer);
        Check($"view panels: it draws the scan's own {first.MirrorCount - markMeshes} mesh(es) again (the same mesh and materials, no copy), with its {markMeshes} of marks (VP-2), in a world of its own, lit by two lights riding with its own eye",
            first.MirrorCount == _meshes.Count + markMeshes && first.MirrorCount > 0 && _meshes.All(m => first.Mirrors.Any(c => c.Mesh == m.Mesh && c.MaterialOverride == m.MaterialOverride))
            && first.View.World3D != GetViewport().World3D && first.Rig.Camera.GetChildren().OfType<DirectionalLight3D>().Count() == 2);
        Check("view panels: the line under the scan's name counts them", _statusLabel.Text.Contains("1 view panel") && !_statusLabel.Text.Contains("most allowed"));
        await Snapshot("viewpanels-1-this-view");

        // ---- It draws only when something in it changes (the 30 frames a second floor).
        await Frames(10);
        int drawsBefore = first.Draws;
        ulong began = Time.GetTicksMsec();
        await Frames(45);
        ulong spent = Time.GetTicksMsec() - began;
        int drawnStill = first.Draws - drawsBefore;
        Check($"view panels: still, a panel draws only now and then ({drawnStill} times in {spent} ms; the catch-all every {ViewPanel.IdleMsec} ms)", drawnStill <= (int)(spent / ViewPanel.IdleMsec) + 1);
        if (DisplayServer.GetName() != "headless")
        {
            first.Due();
            for (int i = 0; i < 4; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            Image? picture = first.View.GetTexture()?.GetImage();
            Color backdrop = _grid.Background;
            // Points on a grid over the panel's picture: how many are not the backdrop.
            int onScan = 0, looked = 0;
            if (picture != null && !picture.IsEmpty())
                for (int y = 4; y < 40; y++)
                    for (int x = 4; x < 40; x++)
                    {
                        Color seen = picture.GetPixel(x * picture.GetWidth() / 44, y * picture.GetHeight() / 44);
                        looked++;
                        if (Mathf.Abs(seen.R - backdrop.R) + Mathf.Abs(seen.G - backdrop.G) + Mathf.Abs(seen.B - backdrop.B) > 0.1f) onScan++;
                    }
            Check($"view panels: the panel shows the scan ({onScan} of {looked} points looked at are not the backdrop)", onScan > looked / 50);
        }

        // ---- By hand: a drag and the wheel in a panel move the panel's eye, not the main view's.
        Quaternion mainBefore = _rig.Orientation, panelBefore = first.Rig.Orientation;
        float mainDistance = _rig.Distance;
        // Begun clear of the features' names drawn in it, which a drag would move instead (VP-2).
        Rect2 body = first.Body.GetGlobalRect();
        Vector2 middle = new[] { 0.5f, 0.3f, 0.7f, 0.2f, 0.8f }.SelectMany(y => new[] { 0.5f, 0.3f, 0.7f, 0.15f, 0.85f }.Select(x => body.Position + body.Size * new Vector2(x, y)))
            .FirstOrDefault(at => first.Labels.EntryAt(first.FromWindow(at)) == null, body.GetCenter());
        await DragOnScreen(middle, middle + new Vector2(70f, 0f));
        Check("view panels: dragging in a panel turns the panel, and not the main view", first.Rig.Orientation.AngleTo(panelBefore) > 0.2f && _rig.Orientation.AngleTo(mainBefore) < 1e-4f);
        float panelDistance = first.Rig.Distance;
        GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.WheelUp, Pressed = true, Position = middle, GlobalPosition = middle, Factor = 1f }, inLocalCoords: true);
        GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.WheelUp, Pressed = false, Position = middle, GlobalPosition = middle, Factor = 1f }, inLocalCoords: true);
        await Settled();
        Check($"view panels: the wheel over a panel zooms the panel ({panelDistance:0.###} to {first.Rig.Distance:0.###}), and not the main view ({mainDistance:0.###} to {_rig.Distance:0.###})",
            first.Rig.Distance < panelDistance * 0.97f && Mathf.IsEqualApprox(_rig.Distance, mainDistance, mainDistance * 1e-4f));

        // ---- The link: turning with the main view, keeping its side.
        first.LinkButton.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        Quaternion relation = _rig.Orientation.Inverse() * first.Rig.Orientation;
        Quaternion panelLinked = first.Rig.Orientation;
        _rig.OrbitBy(new Vector2(150f, 40f));
        await Frames(3);
        Quaternion relationAfter = _rig.Orientation.Inverse() * first.Rig.Orientation;
        Check("view panels: with its link on, it turns as the main view turns, keeping its side",
            first.Linked && first.LinkButton.On && relation.AngleTo(relationAfter) < 1e-3f && first.Rig.Orientation.AngleTo(panelLinked) > 0.1f);
        first.LinkButton.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        Quaternion panelOwn = first.Rig.Orientation;
        _rig.OrbitBy(new Vector2(-120f, 0f));
        await Frames(3);
        Check("view panels: with its link off, it stays as it is when the main view turns", !first.Linked && !first.LinkButton.On && first.Rig.Orientation.AngleTo(panelOwn) < 1e-4f);

        // ---- From another side.
        BarChosen(BarPanelSide + 1);
        await Frames(4);
        ViewPanel? behind = _viewPanels.Count == 2 ? _viewPanels[1] : null;
        (Vector3 behindWay, _, string behindName) = PanelSide(1);
        Check($"view panels: New view panel from another side › {behindName}: it looks at the scan {SideWords(behindName)}, at the main view's zoom, and is the panel in use",
            behind != null && behind.Title == behindName && behind.Rig.ViewBasis.Z.Dot(behindWay.Normalized()) > 0.999f
            && Mathf.IsEqualApprox(behind.Rig.Distance, _rig.Distance, _rig.Distance * 1e-3f) && behind.InUse && !first.InUse);
        await Snapshot("viewpanels-2-another-side");

        // ---- The limit: at four, a new one is refused with P1-many's word, and nothing is closed.
        while (_viewPanels.Count < _viewPanelLimit && NewPanelThisView() != null) { }
        await Frames(2);
        List<ViewPanel> four = _viewPanels.ToList();
        ViewPanel? refused = NewPanelThisView();
        await Frames(3);
        Check("view panels: at the limit (4 as Bones starts) a new one is refused with a word over the view, none of the person's closed; the line under the name says so",
            refused == null && _viewPanels.SequenceEqual(four) && four.Count == ViewPanelLimitAtStart && _panelLimitNote.Visible
            && _panelLimitWords.Text.StartsWith("4 view panels are open, the most Preferences allows. Close one, or change the limit") && _statusLabel.Text.Contains("4 view panels · the most allowed"));
        await Snapshot("viewpanels-3-the-limit");
        _panelLimitNote.Visible = false;

        // ---- Arranging them.
        foreach (PanelArrangement how in System.Enum.GetValues<PanelArrangement>())
        {
            BarChosen(BarArrange + (int)how);
            await Frames(2);
            Check($"view panels: Arrange › {ArrangementNames[(int)how]}: every panel inside the view{(how == PanelArrangement.Cascade ? "" : ", none over another")}",
                _viewPanels.All(Inside) && (how == PanelArrangement.Cascade || Apart(_viewPanels)));
            if (how == PanelArrangement.InAGrid) await Snapshot("viewpanels-4-in-a-grid");
        }

        // ---- A panel's own menu (P1-menu).
        OpenPanelMenu(first, first.MenuButton.GetGlobalRect().End);
        await Frames(2);
        IReadOnlyList<BarLine> own = _bar.LinesOf(_panelMenu);
        List<string> ownWords = own.Where(l => l.Kind != LineKind.Gap).Select(l => l.Kind == LineKind.Heading ? "# " + l.Text : l.Text).ToList();
        int[] kept = { BarPanelBookmark, BarPanelPicture };
        Check("view panels: a panel's own menu has P1-menu's lines; Show marks and measurements ticked and working (VP-2); its own Display a working submenu (VP-3c); its bookmark and its picture ready (VP-4); Close is Ctrl+W; Duplicate greyed at the limit",
            _bar.OpenMenu == _panelMenu && ownWords.SequenceEqual(new[] { "# View 1 · view panel", "Rename…", "Look from", "Fit the scan in the panel", "Turn with the main view", "Show marks and measurements", "Display",
                "Swap with the main view", "Duplicate", "Bookmark this panel's view", "Picture of this panel…", "Bring to the front", "Close" })
            && kept.All(id => own.Single(l => l.Id == id) is { Disabled: false } line && !line.Tip.StartsWith(NotReady) && line.Tip.Length > 40)
            && own.Single(l => l.Id == BarPanelMarks) is { Kind: LineKind.Tick, On: true, Disabled: false }
            && own.Single(l => l.Id == BarPanelClose).Key == "Ctrl+W" && own.Single(l => l.Id == BarPanelDuplicate).Disabled
            && own.Single(l => l.Id == BarSubPanelLook) is { Kind: LineKind.Sub } look && look.SubMenu == _panelLookMenu
            && own.Single(l => l.Id == BarPanelDisplay) is { Kind: LineKind.Sub, Disabled: false } display && display.SubMenu == _panelDisplayMenu);
        _bar.Close();

        // ---- Renaming, and looking from a side.
        ViewPanelChosen(BarPanelRename);
        await Frames(2);
        bool boxShown = first.NameBox.Visible && !first.TitleLabel.Visible;
        first.NameBox.Text = "Head · close";
        first.NameBox.EmitSignal(LineEdit.SignalName.TextSubmitted, first.NameBox.Text);
        await Frames(1);
        Check("view panels: Rename… turns the name on the strip into a box; Enter keeps the person's name",
            boxShown && first.Title == "Head · close" && first.NamedByPerson && !first.NameBox.Visible && first.TitleLabel.Text == "Head · close");
        _panelForMenu = first;
        (Vector3 rightWay, _, _) = PanelSide(4);
        ViewPanelChosen(BarPanelLook + 4);
        await Settled();
        Check("view panels: Look from turns the panel to that side; a name of the person's own stays", first.Rig.ViewBasis.Z.Dot(rightWay.Normalized()) > 0.99f && first.Title == "Head · close");
        ViewPanel second = _viewPanels.First(p => p != first);
        _panelForMenu = second;
        (_, _, string aboveName) = PanelSide(2);
        ViewPanelChosen(BarPanelLook + 2);
        await Settled();
        Check($"view panels: a name the app gave becomes the side's ('{second.Title}')", second.Title == aboveName && !second.NamedByPerson);

        // ---- Swap with the main view.
        _panelForMenu = first;
        Quaternion mainTurn = _rig.Orientation, panelTurn = first.Rig.Orientation;
        ViewPanelChosen(BarPanelSwap);
        await Frames(2);
        Check("view panels: Swap with the main view: each takes the other's view", _rig.Orientation.AngleTo(panelTurn) < 1e-3f && first.Rig.Orientation.AngleTo(mainTurn) < 1e-3f);

        // ---- Moved by its strip, resized by its corner, kept inside the view.
        Vector2 size = new(300f, 260f);
        first.Place(new Rect2(Room().GetCenter() - size * 0.5f, size));
        UsePanel(first);
        await Frames(2);
        Vector2 placeBefore = first.Position;
        Vector2 grip = first.TitleLabel.GetGlobalRect().GetCenter();
        await DragOnScreen(grip, grip + new Vector2(-50f, -40f));
        Check("view panels: dragged by its strip, it moves with the pointer", first.Position.DistanceTo(placeBefore + new Vector2(-50f, -40f)) < 2f && first.Size == size);
        grip = first.TitleLabel.GetGlobalRect().GetCenter();
        await DragOnScreen(grip, grip + new Vector2(5000f, 5000f));
        Check("view panels: dragged off the view, it stops at its edge", Inside(first) && first.Position.DistanceTo(Room().Size - size) < 1f);
        first.Place(new Rect2(new Vector2(100f, 100f), size));
        await Frames(2);
        Vector2 corner = first.GetGlobalRect().End - new Vector2(4f, 4f);
        await DragOnScreen(corner, corner + new Vector2(60f, 40f));
        bool grew = first.Size.DistanceTo(size + new Vector2(60f, 40f)) < 2f && first.Position == new Vector2(100f, 100f);
        corner = first.GetGlobalRect().End - new Vector2(4f, 4f);
        await DragOnScreen(corner, corner - new Vector2(1000f, 1000f));
        Check("view panels: its lower right corner resizes it, no smaller than a panel can be used", grew && first.Size == new Vector2(ViewPanel.SmallestWidth, ViewPanel.SmallestHeight));
        Vector2 leftEdge = first.GetGlobalRect().Position + new Vector2(2f, first.Size.Y * 0.5f);
        float rightSide = first.Position.X + first.Size.X;
        await DragOnScreen(leftEdge, leftEdge - new Vector2(40f, 0f));
        Check("view panels: its left edge resizes it, its right side staying put", Mathf.IsEqualApprox(first.Position.X + first.Size.X, rightSide, 1f) && first.Size.X > ViewPanel.SmallestWidth + 30f);

        // ---- Its keys: Ctrl+W closes the one in use; Ctrl+Alt+N opens one.
        UsePanel(first);
        _UnhandledKeyInput(new InputEventKey { Keycode = Key.W, Pressed = true, CtrlPressed = true });
        await Frames(2);
        Check("view panels: Ctrl+W closes the panel in use, and only it; another becomes the one in use",
            !_viewPanels.Contains(first) && _viewPanels.Count == 3 && _panelInUse != null && _viewPanels.Contains(_panelInUse) && _panelInUse.InUse && _statusLabel.Text.Contains("3 view panels"));
        _UnhandledKeyInput(new InputEventKey { Keycode = Key.N, Pressed = true, CtrlPressed = true, AltPressed = true });
        await Frames(2);
        Check("view panels: Ctrl+Alt+N opens one from the view as it is", _viewPanels.Count == 4 && _viewPanels[^1].Rig.Orientation.AngleTo(_rig.Orientation) < 1e-3f);

        // ---- Close every view panel; All six, arranged.
        BarChosen(BarClosePanels);
        await Frames(2);
        Check("view panels: Close every view panel closes them all, and the line under the name no longer counts them", _viewPanels.Count == 0 && !_statusLabel.Text.Contains("view panel"));
        int opened = OpenAllSix();
        await Frames(3);
        Check($"view panels: All six, arranged: as many as the limit allows ({opened}), in a grid, and a word for the rest",
            opened == ViewPanelLimitAtStart && _viewPanels.Count == ViewPanelLimitAtStart && Apart(_viewPanels) && _viewPanels.All(Inside)
            && _panelLimitNote.Visible && _panelLimitWords.Text.StartsWith("2 of the six could not be opened."));
        await Snapshot("viewpanels-5-all-six");
        // Every control on the panels and every line of their menus has its tooltip, with four panels and the limit's word on show.
        _panelForMenu = _viewPanels[0];
        List<Control> onPanels = EveryNodeUnder(_viewPanelLayer).OfType<Control>().Where(ActedOn).ToList();
        List<string> bare = onPanels.Where(c => string.IsNullOrWhiteSpace(c.TooltipText)).Select(Named).ToList();
        _bar.FillAll();
        List<BarLine> panelLines = new[] { MenuView, _panelSidesMenu, _arrangeMenu, _panelMenu, _panelLookMenu, _panelDisplayMenu }.SelectMany(m => _bar.LinesOf(m)).Where(l => l.Kind is not (LineKind.Heading or LineKind.Gap)).ToList();
        bare.AddRange(panelLines.Where(l => string.IsNullOrWhiteSpace(l.Tip)).Select(l => "menu line \"" + l.Text + "\""));
        foreach (string missing in bare) GD.Print("  no tooltip: " + missing);
        Check($"view panels: every one of the {onPanels.Count} controls on the panels and the {panelLines.Count} lines of their menus has a tooltip", bare.Count == 0 && onPanels.Count >= 4 * 9 && panelLines.Count > 30);
        _panelLimitNote.Visible = false;

        // ---- VP-2: marks and measurements in a panel.
        if (_modelPanel.CanAddFeatures && _notesFolderOverride != null && _authoringOverride == false)
            await ViewPanelMarksSelfTest(Check);
        else Check("view panels, marks: the scan on show takes features, kept in the test's own folder", false);
        // ---- VP-3a: another scan in a panel, to compare.
        await ViewPanelOtherScanSelfTest(Check);
        // ---- Side by side, and Same scale as the main view (Stage 9, page S6).
        await SideBySideSelfTest(Check);
        // ---- VP-3c: a panel's own Display.
        await ViewPanelDisplaySelfTest(Check);
        // ---- VP-4: the panels kept, with the layout and with a bookmark; a panel's bookmark and picture.
        await ViewPanelKeptSelfTest(Check);
        // ---- VP-5: the Preferences window, and the limit lowered for a slow window.
        await PreferencesSelfTest(Check);
        // ---- VP-6: the three looks of the turning ball and the light, chosen in Preferences.
        await BallLooksSelfTest(Check);
        // ---- The list of 2026-12-10: the saved mark, tooltips' switch, the balls small, colours, menu options found, a slice's two ends.
        await PriorityListSelfTest(Check);
        // A panel open again, for the panels' closing when another scan opens.
        NewPanelThisView();
        await Frames(2);

        // ---- Another scan opens in the main view: the panels close (answer 2).
        if (_pack?.Specimens.FirstOrDefault(s => s.Id != _specimenOnShow?.Id && File.Exists(ScanFileOf(_pack, s))) is { } other)
        {
            SelectInList(other.Id);
            await ScanShown();
            await Frames(3);
            Check("view panels: when another scan opens in the main view, they close", _subject != null && _viewPanels.Count == 0 && _viewPanelLayer.GetChildren().OfType<ViewPanel>().All(p => !p.Visible || p.IsQueuedForDeletion()));
        }
        CloseEveryViewPanel();
        await Frames(2);
    }

    /// <summary>
    /// VP-2: a panel fully working. A point placed by a click in a panel lands
    /// where the panel's eye sees the bone; the panel draws it and places its
    /// name for its own eye; a right-click on it opens its menu, and away from
    /// it the panel's own; its name is moved in the panel; Show marks and
    /// measurements takes them out of the panel and back; Undo takes it all
    /// back, in every view; a distance begun in a panel is finished in the
    /// main view; the brush paints in a panel.
    /// </summary>
    private async Task ViewPanelMarksSelfTest(System.Action<string, bool> Check)
    {
        CloseEveryViewPanel();
        _rig.ResetView(snap: true);
        await Frames(3);
        int featuresBefore = _modelPanel.AllAnnotations().Count();
        ViewPanel? panel = NewPanelFromSide(4);
        if (panel == null)
        {
            Check("view panels, marks: a panel from the right opens", false);
            return;
        }
        Vector2 room = _viewPanelLayer.Size;
        panel.Place(new Rect2(new Vector2(24f, room.Y * 0.18f), new Vector2(Mathf.Min(460f, room.X * 0.45f), Mathf.Min(400f, room.Y * 0.6f))));
        panel.Rig.Fit();
        for (int i = 0; i < 300 && panel.Rig.IsMoving; i++) await Frames(1);
        await Frames(4);
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);

        int ScanMeshes() => _subject == null ? 0 : DrawnMeshes(_subject);
        int MarkMeshes() => DrawnMeshes(_annotationLayer);
        Vector3 World(double[] v) => _subject!.GlobalTransform * new Vector3((float)v[0], (float)v[1], (float)v[2]);
        Vector2 InWindow(Vector2 inPanel) => panel.ToWindow(inPanel);
        void Click(Vector2 at, MouseButton button = MouseButton.Left)
        {
            Viewport window = GetViewport();
            MouseButtonMask mask = button == MouseButton.Right ? MouseButtonMask.Right : MouseButtonMask.Left;
            window.PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, inLocalCoords: true);
            window.PushInput(new InputEventMouseButton { ButtonIndex = button, Pressed = true, Position = at, GlobalPosition = at, ButtonMask = mask }, inLocalCoords: true);
            window.PushInput(new InputEventMouseButton { ButtonIndex = button, Pressed = false, Position = at, GlobalPosition = at }, inLocalCoords: true);
        }

        // A spot on the bone as the panel sees it, near its middle, and what the main view's eye would find through the same spot of the window.
        Vector2 viewSize = panel.View.Size;
        Vector2? spot = null;
        Vector3 spotPoint = Vector3.Zero, spotNormal = Vector3.Up;
        float nearest = float.MaxValue;
        for (int y = 2; y <= 10; y++)
            for (int x = 2; x <= 10; x++)
            {
                Vector2 at = viewSize * new Vector2(x / 12f, y / 12f);
                Vector3 found = Vector3.Zero, normal = Vector3.Up;
                // Clear of the names of the features already there (a click on one chooses it), and of the brush's stroke either side.
                if (new[] { -30f, 0f, 30f }.Any(dx => panel.Labels.Entries.Any(e => e.OnScreen && e.Box.Grow(8f).HasPoint(at + new Vector2(dx, 0f))))) continue;
                if (!InPanel(panel, () => TryPickSurface(at, out found, out normal))) continue;
                float off = at.DistanceSquaredTo(viewSize * 0.5f);
                if (off < nearest) { nearest = off; spot = at; spotPoint = found; spotNormal = normal; }
            }
        if (spot is not { } inPanel)
        {
            Check("view panels, marks: the bone is seen in the panel, to be clicked", false);
            return;
        }
        bool mainFinds = TryPickSurface(InWindow(inPanel), out Vector3 mainPoint, out _);
        int baseMirrors = ScanMeshes() + MarkMeshes();
        Check($"view panels, marks: a panel draws the scan's marks and measurements again with the bone ({panel.MirrorCount} meshes: {ScanMeshes()} of the scan, {MarkMeshes()} of its marks)",
            panel.MirrorCount == baseMirrors && panel.ShowsMarks && panel.Labels.Visible);

        // ---- A point placed by a click in the panel.
        _modelPanel.StartPicking(AnnotationKind.Point);
        await Frames(1);
        int drawsBefore = panel.Draws;
        Click(InWindow(inPanel));
        await Frames(3);
        Annotation? point = _modelPanel.AllAnnotations().Count() == featuresBefore + 1 ? _modelPanel.AllAnnotations().FirstOrDefault(a => a.Id == _modelPanel.SelectedId) : null;
        Vector3 placed = point is { Start.Length: 3 } ? World(point.Start) : Vector3.Inf;
        Vector3 facing = point is { Normal.Length: 3 } ? (_subject!.GlobalBasis * new Vector3((float)point.Normal[0], (float)point.Normal[1], (float)point.Normal[2])).Normalized() : Vector3.Zero;
        Check($"view panels, marks: a click in a panel places a point where the panel's eye sees the bone ({placed.DistanceTo(_subject!.GlobalTransform * spotPoint):0.####} away), facing the panel's eye, not where the main view's eye would find through the same spot{(mainFinds ? $" ({(_subject.GlobalTransform * mainPoint).DistanceTo(placed):0.##} away)" : " (it finds no bone there)")}",
            point is { Kind: AnnotationKind.Point } && placed.DistanceTo(_subject.GlobalTransform * spotPoint) < _subjectRadius * 1e-3f
            && facing.Dot((panel.Rig.Camera.GlobalPosition - placed).Normalized()) > 0f && !_modelPanel.IsPicking
            && (!mainFinds || (_subject.GlobalTransform * mainPoint).DistanceTo(placed) > _subjectRadius * 0.02f));
        if (point == null) return;
        string id = point.Id;
        Check($"view panels, marks: the panel draws the new point at once ({panel.Draws - drawsBefore} draws), the scan's one set shown in every view ({panel.MirrorCount} meshes)",
            panel.Draws > drawsBefore && panel.MirrorCount == ScanMeshes() + MarkMeshes() && MarkMeshes() > baseMirrors - ScanMeshes()
            && panel.Mirrors.Any(m => _annotationLayer.GetNodeOrNull<Node3D>("f_" + id)?.GetChildren().OfType<MeshInstance3D>().Any(o => o.Mesh == m.Mesh) == true));

        // ---- Its name, placed for the panel's own eye.
        _modelPanel.Rename("Point from the right");
        await Frames(3);
        FeatureLabels.Entry? name = panel.Labels.Entries.FirstOrDefault(e => e.Id == id && !e.Minor);
        Vector2 markInPanel = panel.Rig.Camera.UnprojectPosition(placed);
        Check($"view panels, marks: the point's name is in the panel, its callout drawn to the point as the panel sees it ({name?.AnchorOnScreen.DistanceTo(markInPanel) ?? -1:0.0} px off); the panel has every name the main view has",
            name is { Text: "Point from the right", OnScreen: true } && name.AnchorOnScreen.DistanceTo(markInPanel) < 2f && name.AnchorOnScreen.DistanceTo(inPanel) < 3f
            && panel.Labels.Entries.Count == _labels.Entries.Count && _labels.Entries.Any(e => e.Id == id));
        Check("view panels, marks: the feature under a spot of the panel is found with the panel's eye", InPanel(panel, () => FeatureAt(markInPanel)) == id);
        await Snapshot("viewpanels-6-a-point-placed-in-a-panel");

        // ---- Right-clicks: on the point, its own menu; away from any feature, the panel's.
        _bar.Close();
        Click(InWindow(markInPanel), MouseButton.Right);
        await Frames(2);
        Check("view panels, marks: a right-click on a feature in a panel opens that feature's menu, as in the main view", _modelPanel.MenuForId == id && _bar.OpenMenu == _featureMenu);
        _bar.Close();
        await Frames(1);
        Click(InWindow(new Vector2(10f, 10f)), MouseButton.Right);
        await Frames(2);
        Check("view panels, marks: a right-click away from any feature opens the panel's own menu (P1-menu)", _bar.OpenMenu == _panelMenu && _panelForMenu == panel);
        _bar.Close();
        await Frames(1);

        // ---- Its name moved in the panel.
        double[] labelBefore = _modelPanel.AllAnnotations().First(a => a.Id == id).Label.ToArray();
        if (panel.Labels.Entries.FirstOrDefault(e => e.Id == id && !e.Minor) is { } held)
        {
            Vector2 from = held.Box.GetCenter();
            await DragOnScreen(InWindow(from), InWindow(from + new Vector2(40f, 30f)));
            await Frames(2);
            double[] labelAfter = _modelPanel.AllAnnotations().First(a => a.Id == id).Label;
            FeatureLabels.Entry? moved = panel.Labels.Entries.FirstOrDefault(e => e.Id == id && !e.Minor);
            Check($"view panels, marks: a name dragged in a panel moves there and is kept with the feature ({moved?.Box.GetCenter().DistanceTo(from + new Vector2(40f, 30f)) ?? -1:0.0} px from where it was let go)",
                labelAfter.Length == 3 && !labelAfter.SequenceEqual(labelBefore) && moved != null && moved.Box.GetCenter().DistanceTo(from + new Vector2(40f, 30f)) < 3f
                && _labels.Entries.Any(e => e.Id == id && !e.Minor && e.At.DistanceTo(moved.At) < 1e-4f));
        }
        else Check("view panels, marks: the point's name is there to be dragged", false);

        // ---- Show marks and measurements: off, the panel shows the bone alone, and a right-click there opens the panel's menu.
        _panelForMenu = panel;
        ViewPanelChosen(BarPanelMarks);
        await Frames(3);
        bool offDrawn = panel.MirrorCount == ScanMeshes() && !panel.Labels.Visible && !panel.ShowsMarks;
        Click(InWindow(markInPanel), MouseButton.Right);
        await Frames(2);
        bool offMenu = _bar.OpenMenu == _panelMenu;
        _bar.Close();
        await Frames(1);
        _panelForMenu = panel;
        ViewPanelChosen(BarPanelMarks);
        await Frames(3);
        Check("view panels, marks: the panel's menu › Show marks and measurements takes them out of the panel (a right-click there then opens the panel's menu) and puts them back; the main view keeps them",
            offDrawn && offMenu && panel.ShowsMarks && panel.Labels.Visible && panel.MirrorCount == ScanMeshes() + MarkMeshes() && _labels.Entries.Any(e => e.Id == id));

        // ---- Undo, shared: the name's move, the name, the point, from every view.
        for (int i = 0; i < 3; i++) _modelPanel.Undo();
        await Frames(3);
        Check("view panels, marks: Undo takes back what was done in the panel, in every view: the point is gone from the set, the panel and the main view",
            _modelPanel.AllAnnotations().Count() == featuresBefore && _modelPanel.AllAnnotations().All(a => a.Id != id)
            && panel.MirrorCount == baseMirrors && panel.Labels.Entries.All(e => e.Id != id) && _labels.Entries.All(e => e.Id != id));

        // ---- BN (answer 1, D-227): a right-click on the bone in a panel opens the panel's own menu, headed by This spot and
        // Add here, and they act in that panel: it turns about the spot and zooms in to it, the point and the distance are placed where it
        // sees the bone, and a section facing the view faces it. The main view is not touched, and its own right-click still acts there.
        await ViewPanelSpotSelfTest(Check, panel, inPanel, Click);

        // ---- A distance begun in the panel and finished in the main view: one set, whichever view each point is placed in.
        // A spot on the bone in the main view, clear of the panel and of what lies over the view, nearest its middle.
        Rect2 viewRect = _viewArea.GetGlobalRect();
        Vector2? mainSpot = null;
        float closest = float.MaxValue;
        for (int y = 3; y <= 13; y++)
            for (int x = 1; x <= 15; x++)
            {
                Vector2 at = viewRect.Position + viewRect.Size * new Vector2(x / 16f, y / 16f);
                if (panel.GetGlobalRect().Grow(8f).HasPoint(at) || _labels.EntryAt(at) != null || !TryPickSurface(at, out _, out _)) continue;
                float off = at.DistanceSquaredTo(viewRect.GetCenter());
                if (off < closest) { closest = off; mainSpot = at; }
            }
        if (mainSpot is { } inMain)
        {
            _modelPanel.StartPicking(AnnotationKind.Distance);
            Click(InWindow(inPanel));
            await Frames(3);
            int draftMirrors = panel.MirrorCount;
            OnTap(inMain);
            TryPickSurface(inMain, out Vector3 mainEnd, out _);
            bool finished = _modelPanel.FinishPicking();
            await Frames(3);
            Annotation? distance = _modelPanel.AllAnnotations().FirstOrDefault(a => a.Kind == AnnotationKind.Distance && _modelPanel.AllAnnotations().Count() == featuresBefore + 1);
            Check("view panels, marks: a distance begun by a click in a panel (drawn there as it is placed) and finished in the main view is one feature with both points",
                finished && draftMirrors > baseMirrors && distance is { Path.Count: 2 } && World(distance.Path[0]).DistanceTo(_subject!.GlobalTransform * spotPoint) < _subjectRadius * 1e-3f
                && World(distance.Path[1]).DistanceTo(_subject.GlobalTransform * mainEnd) < _subjectRadius * 1e-3f
                && panel.Labels.Entries.Any(e => e.Id == distance.Id) && panel.Labels.Entries.Count == _labels.Entries.Count);
            await Snapshot("viewpanels-7-a-distance-across-views");
            for (int i = 0; i < 4 && _modelPanel.AllAnnotations().Count() > featuresBefore && _modelPanel.CanUndo; i++) _modelPanel.Undo();
            await Frames(2);
        }
        else Check("view panels, marks: the bone is seen in the main view beside the panel, to be clicked", false);

        // ---- The brush in a panel: a drag there paints, and neither view turns.
        EnsureSurface();
        await WaitForSurface();
        if (_surface != null)
        {
            _modelPanel.StartPicking(AnnotationKind.Brush);
            await Frames(2);
            Quaternion panelTurn = panel.Rig.Orientation, mainTurn = _rig.Orientation;
            await DragOnScreen(InWindow(inPanel - new Vector2(24f, 0f)), InWindow(inPanel + new Vector2(24f, 0f)));
            await Frames(2);
            int painted = _modelPanel.LivePaint!.Count;
            Check($"view panels, marks: with the brush in hand, a drag in a panel paints ({painted} points of the surface), turning neither the panel nor the main view",
                _modelPanel.IsPainting && panel.Input.PaintMode && painted > 0 && panel.Rig.Orientation.AngleTo(panelTurn) < 1e-4f && _rig.Orientation.AngleTo(mainTurn) < 1e-4f);
            _modelPanel.StopPainting();
            for (int i = 0; i < 4 && _modelPanel.AllAnnotations().Count() > featuresBefore && _modelPanel.CanUndo; i++) _modelPanel.Undo();
            await Frames(2);
        }
        Check("view panels, marks: everything placed in the test is taken back", _modelPanel.AllAnnotations().Count() == featuresBefore && !_modelPanel.IsPicking && !_modelPanel.IsPainting);
        CloseEveryViewPanel();
        await Frames(2);
    }

    /// <summary>
    /// BN (answer 1, D-227): the panel's menu from a right-click on
    /// the bone in it, headed by This spot and Add here; each line acting in
    /// that panel and never in the main view; none of them while something is
    /// being placed (as in the main view); the main view's own right-click
    /// still acting in the main view. Leaves nothing placed, no section, and
    /// both views as they were.
    /// </summary>
    private async Task ViewPanelSpotSelfTest(System.Action<string, bool> Check, ViewPanel panel, Vector2 inPanel, System.Action<Vector2, MouseButton> Click)
    {
        if (_subject == null) return;
        int featuresBefore = _modelPanel.AllAnnotations().Count();
        Vector2 viewSize = panel.View.Size;
        Vector3 World(double[] v) => _subject!.GlobalTransform * new Vector3((float)v[0], (float)v[1], (float)v[2]);
        float near = _subjectRadius * 1e-3f;
        async Task Settled()
        {
            for (int i = 0; i < 300 && (panel.Rig.IsMoving || _rig.IsMoving); i++) await Frames(1);
            await Frames(2);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        }
        async Task RightClickAt(Vector2 at)
        {
            _bar.Close();
            await Frames(1);
            Click(panel.ToWindow(at), MouseButton.Right);
            await Frames(2);
        }
        async Task FitPanel()
        {
            _panelForMenu = panel;
            ViewPanelChosen(BarPanelFit);
            await Settled();
        }
        List<string> Words() => _bar.LinesOf(_panelMenu).Where(l => l.Kind != LineKind.Gap && l.Id != BarMapHere).Select(l => l.Kind == LineKind.Heading ? "# " + l.Text : l.Text).ToList();
        bool MainAsItWas(Vector3 pivot, float distance, Quaternion turn) =>
            _rig.Pivot.DistanceTo(pivot) < 1e-5f && Mathf.IsEqualApprox(_rig.Distance, distance) && _rig.Orientation.AngleTo(turn) < 1e-5f;

        await FitPanel();
        // A spot of bare bone in the panel, near its middle: on the bone, in no feature's region (read once the scan's surface is,
        // as a right-click there opens that feature's menu), clear of the names (a click on one chooses it).
        EnsureSurface();
        await WaitForSurface();
        Vector2? bareSpot = null;
        float nearest = float.MaxValue;
        for (int y = 2; y <= 10; y++)
            for (int x = 2; x <= 10; x++)
            {
                Vector2 at = viewSize * new Vector2(x / 12f, y / 12f);
                if (panel.Labels.Entries.Any(e => e.OnScreen && e.Box.Grow(8f).HasPoint(at))) continue;
                if (InPanel(panel, () => FeatureAt(at)).Length > 0 || !InPanel(panel, () => TryPick(at, out _, out _))) continue;
                float off = at.DistanceSquaredTo(viewSize * 0.5f);
                if (off < nearest) { nearest = off; bareSpot = at; }
            }
        if (bareSpot is not { } bare)
        {
            Check("view panels, This spot: a spot of bare bone in the panel, in no feature's region, to right-click", false);
            return;
        }
        inPanel = bare;
        Vector3 panelHome = panel.Rig.Pivot;
        float panelHomeDistance = panel.Rig.Distance;
        Vector3 mainPivot = _rig.Pivot;
        float mainDistance = _rig.Distance;
        Quaternion mainTurn = _rig.Orientation;
        string[] ownWords = { "Rename…", "Look from", "Fit the scan in the panel", "Turn with the main view", "Show marks and measurements", "Display",
            "Swap with the main view", "Duplicate", "Bookmark this panel's view", "Picture of this panel…", "Bring to the front", "Close" };

        // ---- The menu: This spot and Add here first, then the panel's own lines; each with its tooltip, saying it acts in this panel.
        await RightClickAt(inPanel);
        Vector3 spot = _menuPoint ?? Vector3.Inf;
        bool onBone = InPanel(panel, () => TryPick(inPanel, out Vector3 seen, out _) && seen.DistanceTo(spot) < near);
        List<string> words = Words();
        List<BarLine> spotLines = _bar.LinesOf(_panelMenu).TakeWhile(l => l.Id != BarPanelRename).Where(l => l.Kind is not (LineKind.Heading or LineKind.Gap)).ToList();
        Check($"view panels, This spot: a right-click on the bone in a panel opens the panel's own menu headed by This spot and Add here, then its own lines (D-227: {string.Join(" | ", words.Take(10))})",
            _bar.OpenMenu == _panelMenu && _panelForMenu == panel && _spotPanel == panel && onBone
            && words.SequenceEqual(new[] { $"# {panel.Title} · view panel", "# This spot", "Turn about this point", "Zoom in here", "Slice through here", "# Add here", "Point", "Note on the bone", "Distance from here" }.Concat(ownWords))
            && _bar.LinesOf(_panelMenu).Single(l => l.Id == BarSubSection).SubMenu == MenuSectionHere);
        Check("view panels, This spot: each of its lines has its tooltip, Turn about this point and Zoom in here saying they act in this panel",
            spotLines.Count >= 6 && spotLines.All(l => !string.IsNullOrWhiteSpace(l.Tip))
            && spotLines.Where(l => l.Id is BarTurnHere or BarZoomHere).All(l => l.Tip.Contains("this panel")));

        // ---- Turn about this point: the panel turns about the spot; the main view is not touched. Fit the scan in the panel brings the whole scan back.
        _bar.Close();
        BarChosen(BarTurnHere);
        await Settled();
        Vector2 seenAt = panel.Rig.Camera.UnprojectPosition(spot);
        bool turned = panel.Rig.Pivot.DistanceTo(spot) < near && seenAt.DistanceTo(viewSize * 0.5f) < 2f && Mathf.IsEqualApprox(panel.Rig.Distance, panelHomeDistance, panelHomeDistance * 1e-3f);
        bool mainKept = MainAsItWas(mainPivot, mainDistance, mainTurn);
        await FitPanel();
        Check($"view panels, This spot: Turn about this point brings the spot to the middle of the panel ({seenAt.DistanceTo(viewSize * 0.5f):0.0} px off) and turns the panel about it, the main view not touched; Fit the scan in the panel brings the whole scan back",
            turned && mainKept && panel.Rig.Pivot.DistanceTo(panelHome) < near && MainAsItWas(mainPivot, mainDistance, mainTurn));

        // ---- Zoom in here: the panel comes closer to the spot, at its middle; the main view is not touched.
        await RightClickAt(inPanel);
        Vector3 zoomSpot = _menuPoint ?? Vector3.Inf;
        _bar.Close();
        BarChosen(BarZoomHere);
        await Settled();
        seenAt = panel.Rig.Camera.UnprojectPosition(zoomSpot);
        Check($"view panels, This spot: Zoom in here comes closer to the spot in the panel ({panelHomeDistance:0.###} to {panel.Rig.Distance:0.###}), at its middle, the main view not touched",
            _spotPanel == panel && panel.Rig.Distance < panelHomeDistance * 0.8f && panel.Rig.Pivot.DistanceTo(zoomSpot) < near && seenAt.DistanceTo(viewSize * 0.5f) < 2f
            && MainAsItWas(mainPivot, mainDistance, mainTurn));
        await Snapshot("viewpanels-8-zoomed-in-here-in-a-panel");
        await FitPanel();

        // ---- Add here › Point: a point where the panel sees the bone, facing its eye, in the scan's one set.
        await RightClickAt(inPanel);
        Vector3 pointSpot = _menuPoint ?? Vector3.Inf;
        _bar.Close();
        BarChosen(BarPointHere);
        await Frames(3);
        Annotation? added = _modelPanel.AllAnnotations().Count() == featuresBefore + 1 ? _modelPanel.AllAnnotations().FirstOrDefault(a => a.Id == _modelPanel.SelectedId) : null;
        Vector3 addedAt = added is { Start.Length: 3 } ? World(added.Start) : Vector3.Inf;
        Vector3 facing = added is { Normal.Length: 3 } ? (_subject.GlobalBasis * new Vector3((float)added.Normal[0], (float)added.Normal[1], (float)added.Normal[2])).Normalized() : Vector3.Zero;
        Check($"view panels, This spot: Add here › Point marks the spot where the panel sees the bone ({addedAt.DistanceTo(pointSpot):0.####} away), facing the panel's eye, into the scan's one set (in the panel and the main view)",
            added is { Kind: AnnotationKind.Point } && addedAt.DistanceTo(pointSpot) < near && facing.Dot((panel.Rig.Camera.GlobalPosition - addedAt).Normalized()) > 0f
            && !_modelPanel.IsPicking && panel.Labels.Entries.Any(e => e.Id == added.Id) && _labels.Entries.Any(e => e.Id == added.Id));
        if (added != null)
        {
            _modelPanel.Undo();
            await Frames(2);
        }

        // ---- Add here › Distance from here: begun at the spot as the panel sees it; the next point is clicked in any view.
        await RightClickAt(inPanel);
        Vector3 distanceSpot = _menuPoint ?? Vector3.Inf;
        _bar.Close();
        BarChosen(BarDistanceHere);
        await Frames(2);
        Annotation? draft = _modelPanel.Draft;
        Check("view panels, This spot: Add here › Distance from here begins a distance at the spot as the panel sees it, the next point to be clicked in any view",
            _modelPanel.IsPicking && draft is { Kind: AnnotationKind.Distance, Path.Count: 1 } && World(draft.Path[0]).DistanceTo(distanceSpot) < near);

        // While something is being placed, a right-click on the bone in the panel gives the panel's menu alone, as the main view gives no spot then.
        Vector2? other = null;
        for (int y = 2; y <= 10 && other == null; y++)
            for (int x = 2; x <= 10 && other == null; x++)
            {
                Vector2 at = viewSize * new Vector2(x / 12f, y / 12f);
                if (at.DistanceTo(inPanel) < 40f || panel.Labels.Entries.Any(e => e.OnScreen && e.Box.Grow(8f).HasPoint(at))) continue;
                if (InPanel(panel, () => FeatureAt(at)).Length == 0 && InPanel(panel, () => TryPick(at, out _, out _))) other = at;
            }
        if (other is { } elsewhere)
        {
            // The right button takes back first (2026-12-11): the point the distance began at goes, and no menu opens; with none left it is a right-click as before.
            int spotsWere = _modelPanel.SpotsPicked;
            await RightClickAt(elsewhere);
            bool tookBack = spotsWere == 1 && _modelPanel.SpotsPicked == 0 && _bar.OpenMenu != _panelMenu && _modelPanel.IsPicking;
            await RightClickAt(elsewhere);
            Check("view panels, This spot: while a distance is being placed, a right-click in a panel takes its last point back; with none left, a right-click on the bone there opens the panel's menu without This spot or Add here, as the main view gives none then",
                tookBack && _bar.OpenMenu == _panelMenu && _spotPanel == null && Words().SequenceEqual(new[] { $"# {panel.Title} · view panel" }.Concat(ownWords)) && _modelPanel.IsPicking);
            _bar.Close();
        }
        else Check("view panels, This spot: a second spot on the bone in the panel, to right-click while placing", false);
        _modelPanel.CancelPicking();
        await Frames(2);

        // ---- Section through here › Facing the view: through the spot, flat to the panel (not to the main view).
        await RightClickAt(inPanel);
        Vector3 sectionSpot = _menuPoint ?? Vector3.Inf;
        bool offered = _bar.OpenSubOf(_panelMenu, BarSubSection) && _bar.OpenSubMenu == MenuSectionHere && _bar.LinesOf(MenuSectionHere).Any(l => l.Id == SectionHereFacing);
        _bar.Close();
        BarChosen(SectionHereFacing);
        await SectionLaid();
        Vector3 inModel = _subject.GlobalTransform.AffineInverse() * sectionSpot;
        Vector3 panelWay = TowardViewerInModel(panel.Rig.Camera), mainWay = TowardViewerInModel(_rig.Camera);
        Vector3 axis = _section is { } laid ? new Vector3((float)laid.Axis[0], (float)laid.Axis[1], (float)laid.Axis[2]).Normalized() : Vector3.Zero;
        Check($"view panels, This spot: Slice through here › Facing the view lays the plane through the spot, flat to the panel (its axis {axis.Dot(panelWay):0.###} along the panel's eye, {axis.Dot(mainWay):0.###} along the main view's)",
            offered && _section is { Kind: SectionKind.FacingView } plane && Mathf.Abs((float)plane.Beyond(inModel.X, inModel.Y, inModel.Z)) < 0.01f
            && axis.Dot(panelWay) > 0.999f && axis.Dot(mainWay) < 0.9f && MainAsItWas(mainPivot, mainDistance, mainTurn));
        await Snapshot("viewpanels-9-a-section-facing-a-panel");
        SetSection(null);
        await Frames(2);

        // ---- The main view's own right-click on the bone still acts in the main view, not in the panel.
        OpenModelMenu(panel.ToWindow(inPanel), spot);
        bool mainSpotLines = _spotPanel == null && _bar.OpenMenu == MenuModel && _bar.LinesOf(MenuModel).Any(l => l.Id == BarTurnHere);
        Vector3 panelPivot = panel.Rig.Pivot;
        _bar.Close();
        BarChosen(BarTurnHere);
        await Settled();
        Check("view panels, This spot: the model's menu, from a right-click in the main view, still turns the main view about its spot and not the panel",
            mainSpotLines && _rig.Pivot.DistanceTo(spot) < near && panel.Rig.Pivot.DistanceTo(panelPivot) < near);
        _rig.ResetView(snap: true);
        await Settled();
        Check("view panels, This spot: nothing placed is left, no slice, the panel and the main view as they were",
            _modelPanel.AllAnnotations().Count() == featuresBefore && !_modelPanel.IsPicking && _section == null && panel.Rig.Pivot.DistanceTo(panelHome) < near);
    }

    /// <summary>
    /// VP-3a: another scan in a view panel, to compare. Open into existing
    /// view on a scan's right-click (after Show it) opens it in a panel over
    /// the scan on show, read as the main view reads one (a word while a
    /// large one is read); the panel draws that scan, held in a world of its
    /// own that no view draws, framed and lit for its own size, with its own
    /// marks and their names (which take no clicks), its figures in its own
    /// units; the main view is not touched. Its menu is P1-menu's, Swap
    /// greyed; Look from turns to its own sides and keeps its name; a
    /// right-click on its bone offers turning and zooming there, the rest
    /// greyed; a click on it places nothing in the scan on show's set;
    /// Duplicate shares the scan; a bookmark of it opens as it keeps it; the
    /// scan on show opens again as a panel of its own; at the limit nothing is
    /// read. Closing its last panel puts it back among the scans kept ready,
    /// and showing it in the main view then is immediate. Ends with that scan
    /// on show and no panel open.
    /// </summary>
    private async Task ViewPanelOtherScanSelfTest(System.Action<string, bool> Check)
    {
        CloseEveryViewPanel();
        await Frames(2);
        if (_pack == null || _specimenOnShow == null || _subject == null)
        {
            Check("view panels, another scan: a scan is on show to open another beside", false);
            return;
        }
        // Another scan of the pack to compare with: one with marks of its own shown, so that they can be looked at, when there is one;
        // when the only such scan is the one on show, another goes in the main view first.
        bool HasShownMarks(Specimen s) => HeldModelOf(s) is { } m && HeldFeatures(m).Any(a => a.Shown);
        List<Specimen> withFiles = _pack.Specimens.Where(s => !_pack.IsOwn(s) && File.Exists(ScanFileOf(_pack, s))).ToList();
        Specimen? other = withFiles.FirstOrDefault(s => s.Id != _specimenOnShow.Id && HasShownMarks(s));
        if (other == null && HasShownMarks(_specimenOnShow) && withFiles.FirstOrDefault(s => s.Id != _specimenOnShow.Id) is { } plain)
        {
            other = _specimenOnShow;
            SelectInList(plain.Id);
            await ScanShown();
        }
        other ??= withFiles.FirstOrDefault(s => s.Id != _specimenOnShow?.Id);
        if (other == null || _specimenOnShow == null || _subject == null)
        {
            Check("view panels, another scan: the pack holds another scan to open beside the one on show", false);
            return;
        }
        _rig.ResetView(snap: true);
        await Frames(2);
        string path = ScanFileOf(_pack, other);
        Specimen mainScan = _specimenOnShow;
        int mainMeshes = _meshes.Count, featuresBefore = _modelPanel.AllAnnotations().Count();
        Quaternion mainTurn = _rig.Orientation;
        float mainDistance = _rig.Distance;
        Vector3 mainPivot = _rig.Pivot;
        double scaleBefore = Measure.ModelScale;
        bool MainAsItWas() => _specimenOnShow?.Id == mainScan.Id && _meshes.Count == mainMeshes && _rig.Orientation.AngleTo(mainTurn) < 1e-4f
            && Mathf.IsEqualApprox(_rig.Distance, mainDistance, mainDistance * 1e-5f) && _rig.Pivot.DistanceTo(mainPivot) < _subjectRadius * 1e-5f;
        void Click(Vector2 at, MouseButton button)
        {
            Viewport window = GetViewport();
            MouseButtonMask mask = button == MouseButton.Right ? MouseButtonMask.Right : MouseButtonMask.Left;
            window.PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, inLocalCoords: true);
            window.PushInput(new InputEventMouseButton { ButtonIndex = button, Pressed = true, Position = at, GlobalPosition = at, ButtonMask = mask }, inLocalCoords: true);
            window.PushInput(new InputEventMouseButton { ButtonIndex = button, Pressed = false, Position = at, GlobalPosition = at }, inLocalCoords: true);
        }
        async Task Settled()
        {
            for (int i = 0; i < 300 && (_rig.IsMoving || _viewPanels.Any(p => p.Rig.IsMoving)); i++) await Frames(1);
            await Frames(2);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        }

        // ---- A scan's right-click: Open into existing view, after Show it.
        List<(int Id, string Text, bool Available)> scanLines = ScanMenuNow(other.Id);
        int showAt = scanLines.FindIndex(l => l.Id == ScanShow);
        Check("view panels, another scan: a scan's right-click (the bone list, the bookmarks' groups) offers Open into existing view after Show it, with its tooltip",
            showAt >= 0 && showAt + 1 < scanLines.Count && scanLines[showAt + 1] is { Id: ScanOpenInView, Text: "Open into existing view", Available: true }
            && ScanMenuTip(ScanOpenInView, other.Id).Contains("compare"));
        // Read afresh, and in the background as a large scan is (the tests read scans on the spot otherwise).
        _scanCache.Drop(path);
        long backgroundFrom = _backgroundLoadFrom;
        _backgroundLoadFrom = 0;
        _menuScan = other.Id;
        MenuChosen(ScanOpenInView);
        _backgroundLoadFrom = backgroundFrom;
        await Frames(2);
        ViewPanel? panel = _viewPanels.Count == 1 ? _viewPanels[0] : null;
        HeldScan? held = HeldOf(panel);
        bool word = panel?.Word == ReadingWord && held is { IsReady: false, Reading: not null };
        Check("view panels, another scan: Open into existing view opens a panel over the scan on show, holding that scan, read in the background with a word in the panel meanwhile",
            panel != null && held != null && held.Specimen.Id == other.Id && word && panel.InUse && MainAsItWas());
        if (panel == null || held == null) return;
        for (int i = 0; i < 60 * 120 && !held.Clickable && held.Problem.Length == 0; i++) await Frames(1);
        await Frames(3);
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        if (!held.IsReady)
        {
            Check($"view panels, another scan: the scan is read ({held.Problem})", false);
            CloseEveryViewPanel();
            return;
        }

        // ---- What it draws: the other scan, held in a world of its own; the main view untouched.
        int heldMeshes = DrawnMeshes(held.Root!);
        World3D? heldWorld = held.Holder.FindWorld3D();
        Check($"view panels, another scan: once read, the panel draws the other scan ({heldMeshes} meshes) and none of the scan on show's; the scan is held in a world of its own that no view draws, its click surface built a piece at a time",
            panel.Word == "" && panel.MirrorCount == heldMeshes + DrawnMeshes(held.Layer) && heldMeshes > 0 && held.Meshes.All(m => panel.Mirrors.Any(c => c.Mesh == m.Mesh))
            && !panel.Mirrors.Any(c => _meshes.Any(m => m.Mesh == c.Mesh)) && heldWorld != null && heldWorld != GetWorld3D() && heldWorld != panel.View.FindWorld3D()
            && held.Holder.RenderTargetUpdateMode == SubViewport.UpdateMode.Disabled && held.Root!.GetParent() == held.Holder && held.Clickable);
        Check("view panels, another scan: the main view is not touched: the same scan, its meshes and its view", MainAsItWas());
        DirectionalLight3D? key = panel.Rig.Camera.GetNodeOrNull<DirectionalLight3D>("KeyLight");
        Check($"view panels, another scan: the panel is named by the scan ('{panel.Title}'), framed whole for that scan's size, its shadows reaching by that size",
            panel.Title == PanelTitleOf(other) && panel.Rig.Pivot.DistanceTo(held.Bounds.GetCenter()) < held.Radius * 1e-3f && panel.OwnRadius != null
            && Mathf.IsEqualApprox(panel.OwnRadius(), held.Radius) && key != null && Mathf.IsEqualApprox(key.DirectionalShadowMaxDistance, held.Radius * 8f, held.Radius * 0.01f));

        // Two spots of its bone near the middle of the panel, found in its own world: a right-click there, and later marks of its own.
        Vector2 viewSize = panel.View.Size;
        List<(Vector2 At, Vector3 Point, Vector3 Normal)> onBone = new();
        for (int y = 2; y <= 10; y++)
            for (int x = 2; x <= 10; x++)
            {
                Vector2 at = viewSize * new Vector2(x / 12f, y / 12f);
                if (HeldPick(held, panel, at, out Vector3 found, out Vector3 normal)) onBone.Add((at, found, normal));
            }
        onBone = onBone.OrderBy(s => s.At.DistanceSquaredTo(viewSize * 0.5f)).ToList();

        // ---- Its menu: P1-menu's lines, Swap greyed with why.
        OpenPanelMenu(panel, panel.MenuButton.GetGlobalRect().End);
        await Frames(2);
        IReadOnlyList<BarLine> menu = _bar.LinesOf(_panelMenu);
        List<string> words = menu.Where(l => l.Kind != LineKind.Gap).Select(l => l.Kind == LineKind.Heading ? "# " + l.Text : l.Text).ToList();
        Check("view panels, another scan: its menu has P1-menu's lines under the scan's name; Swap with the main view greyed, saying why; each line with its tooltip",
            _bar.OpenMenu == _panelMenu && words.SequenceEqual(new[] { $"# {panel.Title} · view panel", "Rename…", "Look from", "Fit the scan in the panel", "Turn with the main view",
                "Same scale as the main view", "Show marks and measurements", "Display", "Swap with the main view", "Duplicate", "Bookmark this panel's view", "Picture of this panel…", "Bring to the front", "Close" })
            && menu.Single(l => l.Id == BarPanelSwap) is { Disabled: true } swap && swap.Tip.Contains("another scan") && !menu.Single(l => l.Id == BarPanelDuplicate).Disabled
            && menu.Where(l => l.Kind is not (LineKind.Heading or LineKind.Gap)).All(l => !string.IsNullOrWhiteSpace(l.Tip)));
        _bar.Close();

        // ---- Look from: its own sides; the scan's name stays on the strip.
        _panelForMenu = panel;
        (Vector3 rightWay, _, string rightName) = PanelSide(4, panel);
        bool setUp = held.Model?.Views.Orientation != null;
        ViewPanelChosen(BarPanelLook + 4);
        await Settled();
        Check($"view panels, another scan: Look from › {rightName} turns the panel to that side of the other scan ({(setUp ? "by its anatomy" : "named by the screen, from the panel's own view")}), its name staying",
            panel.Rig.ViewBasis.Z.Dot(rightWay.Normalized()) > 0.99f && panel.Title == PanelTitleOf(other)
            && (setUp ? rightName == held.Model!.Views.Labels.Of(BodyDirection.Right) : rightName == ScreenSideNames[4]));
        // Two scans set up in anatomical position, lying differently in their own files: the main view's turning carried to the other scan
        // looks at it from the same side of the body, with the same direction at the top (how a panel first turns another scan then).
        ModelOrientation lyingOne = AnatomicalFrame.FromView(BodyDirection.Anterior, BodyDirection.Superior, new double[] { 0, 0, 1 }, new double[] { 0, 1, 0 });
        ModelOrientation lyingTwo = AnatomicalFrame.FromView(BodyDirection.Right, BodyDirection.Inferior, new double[] { 0.6, 0, 0.8 }, new double[] { 0, 1, 0 });
        bool sameSides = AnatomicalFrame.Directions.All(side =>
        {
            (double[] fromOne, double[] upOne) = AnatomicalFrame.ViewOf(lyingOne, side);
            (double[] fromTwo, double[] upTwo) = AnatomicalFrame.ViewOf(lyingTwo, side);
            Basis carried = new(TurnCarried(LookingFrom(V(fromOne), V(upOne)), lyingOne, lyingTwo));
            return carried.Z.Dot(V(fromTwo).Normalized()) > 0.999f && carried.Y.Dot(V(upTwo).Normalized()) > 0.999f;
        });
        Check("view panels, another scan: with both scans set up, the main view's side of the body is carried to the other scan: each of the six sides, with the same direction at the top", sameSides);
        _panelForMenu = panel;
        ViewPanelChosen(BarPanelFit);
        await Settled();
        // Back to how it started, so that the spots found above are where they were.
        StartPanelOnAgain(panel, held);
        await Settled();

        // ---- A right-click on its bone: This spot's turning and zooming, in that panel; a section and marking greyed.
        if (onBone.Count > 0)
        {
            (Vector2 inPanel, Vector3 spotPoint, _) = onBone[0];
            _bar.Close();
            Click(panel.ToWindow(inPanel), MouseButton.Right);
            await Frames(2);
            List<BarLine> spotLines = _bar.LinesOf(_panelMenu).TakeWhile(l => l.Id != BarPanelRename).ToList();
            Check("view panels, another scan: a right-click on its bone opens the panel's menu headed by This spot, at that spot of the other scan: Turn about this point and Zoom in here; Slice through here and Add here greyed, saying why (its marks are placed with it in the main view, D-229)",
                _bar.OpenMenu == _panelMenu && _spotPanel == panel && _menuPoint is { } menuAt && menuAt.DistanceTo(spotPoint) < held.Radius * 1e-3f
                && spotLines.Single(l => l.Id == BarTurnHere) is { Disabled: false } && spotLines.Single(l => l.Id == BarZoomHere) is { Disabled: false }
                && spotLines.Single(l => l.Id == BarSubSection) is { Disabled: true } cut && cut.Tip.Contains("another scan")
                && new[] { BarPointHere, BarDistanceHere }.All(id => spotLines.Single(l => l.Id == id) is { Disabled: true } line && line.Tip.Contains("another scan") && line.Tip.Contains("main view"))
                && spotLines.Single(l => l.Id == BarNoteHere) is { Disabled: true } note && note.Tip.StartsWith(NotReady));
            _bar.Close();
            Vector3 turnSpot = _menuPoint ?? Vector3.Inf;
            BarChosen(BarTurnHere);
            await Settled();
            Check($"view panels, another scan: Turn about this point brings that spot of the other scan to the middle of its panel ({panel.Rig.Camera.UnprojectPosition(turnSpot).DistanceTo(viewSize * 0.5f):0.0} px off); the main view is not touched",
                panel.Rig.Pivot.DistanceTo(turnSpot) < held.Radius * 1e-3f && panel.Rig.Camera.UnprojectPosition(turnSpot).DistanceTo(viewSize * 0.5f) < 2f && MainAsItWas());
            StartPanelOnAgain(panel, held);
            await Settled();

            // A click on it while a point is being placed in the main view puts nothing into the scan on show's set.
            _modelPanel.StartPicking(AnnotationKind.Point);
            await Frames(1);
            Click(panel.ToWindow(inPanel), MouseButton.Left);
            await Frames(3);
            Check("view panels, another scan: a click on it while a point is being placed puts nothing into the scan on show's set",
                _modelPanel.AllAnnotations().Count() == featuresBefore && _modelPanel.IsPicking);
            _modelPanel.CancelPicking();
            await Frames(2);
        }
        else Check("view panels, another scan: its bone is seen in the panel, to be clicked", false);

        // ---- Duplicate: a second panel of the same scan, held once.
        _panelForMenu = panel;
        ViewPanelChosen(BarPanelDuplicate);
        await Frames(3);
        ViewPanel? copy = _viewPanels.Count == 2 ? _viewPanels[1] : null;
        Check("view panels, another scan: Duplicate opens a second panel of the same scan, held once for both, looking from the same place",
            copy != null && HeldOf(copy) == held && _heldScans.Count == 1 && copy.Rig.Orientation.AngleTo(panel.Rig.Orientation) < 1e-3f && copy.MirrorCount == panel.MirrorCount);

        // ---- A bookmark of it: Open into existing view, after Go to it, opens it as the bookmark keeps it.
        panel.Rig.OrbitBy(new Vector2(90f, 30f));
        panel.Rig.ZoomBy(0.8f);
        await Settled();
        Quaternion keptTurn = panel.Rig.Orientation;
        float keptDistance = panel.Rig.Distance;
        Vector3 keptPivot = panel.Rig.Pivot;
        Bookmark mark = _bookmarks.Add("Seen beside", other.Id, new double[] { keptTurn.X, keptTurn.Y, keptTurn.Z, keptTurn.W }, keptDistance, new double[] { keptPivot.X, keptPivot.Y, keptPivot.Z });
        _bookmarksPanel.Refresh();
        _bookmarksPanel.Select(mark.Id);
        await Frames(2);
        List<(int Id, string Text, bool Available)> markLines = _bookmarksPanel.MenuNow();
        int goAt = markLines.FindIndex(l => l.Text == "Go to it");
        bool offered = goAt >= 0 && goAt + 1 < markLines.Count && markLines[goAt + 1] is { Text: "Open into existing view", Available: true };
        if (offered) _bookmarksPanel.MenuAction(markLines[goAt + 1].Id);
        await Frames(3);
        ViewPanel? fromMark = _viewPanels.Count == 3 ? _viewPanels[2] : null;
        Check("view panels, another scan: a bookmark's right-click offers Open into existing view after Go to it: the bookmark's scan in a panel named by the bookmark and seen as it keeps it, the scan held once",
            offered && fromMark != null && HeldOf(fromMark) == held && fromMark.Title == "Seen beside" && fromMark.Rig.Orientation.AngleTo(keptTurn) < 1e-3f
            && Mathf.IsEqualApprox(fromMark.Rig.Distance, keptDistance, keptDistance * 1e-3f) && fromMark.Rig.Pivot.DistanceTo(keptPivot) < held.Radius * 1e-3f && _heldScans.Count == 1);
        _bookmarks.Remove(mark.Id);
        _bookmarksPanel.Refresh();

        // ---- The scan on show, opened into existing view: a panel of it, as New view panel opens; at the limit, nothing is read.
        _menuScan = mainScan.Id;
        MenuChosen(ScanOpenInView);
        await Frames(3);
        ViewPanel? same = _viewPanels.Count == 4 ? _viewPanels[3] : null;
        bool sameOk = same != null && HeldOf(same) == null && same.MirrorCount == DrawnMeshes(_subject!) + DrawnMeshes(_annotationLayer) && same.Rig.Orientation.AngleTo(_rig.Orientation) < 1e-3f;
        Specimen? third = withFiles.FirstOrDefault(s => s.Id != mainScan.Id && s.Id != other.Id);
        if (third != null)
        {
            _menuScan = third.Id;
            MenuChosen(ScanOpenInView);
            await Frames(2);
        }
        Check("view panels, another scan: the scan on show, opened into existing view, opens in a panel of its own as New view panel does; at the limit another is refused with the limit's word, nothing read",
            sameOk && _viewPanels.Count == ViewPanelLimitAtStart && (third == null || (_panelLimitNote.Visible && _heldScans.Count == 1 && !_scanLoads.Any(l => l.Path == ScanFileOf(_pack, third)))));
        _panelLimitNote.Visible = false;

        // ---- Closing: held while any panel shows it; with the last, back among the scans kept ready.
        ClosePanel(panel);
        await Frames(2);
        bool stillHeld = _heldScans.Contains(held) && held.IsReady && copy != null && HeldOf(copy) == held;
        foreach (ViewPanel left in _viewPanels.Where(p => HeldOf(p) == held).ToList()) ClosePanel(left);
        await Frames(2);
        Check("view panels, another scan: it stays held while a panel shows it; with its last panel closed it goes back among the scans kept ready, its world freed",
            stillHeld && _heldScans.Count == 0 && _panelScans.Count == 0 && _scanCache.Holds(path) && !IsInstanceValid(held.Holder) && MainAsItWas());
        CloseEveryViewPanel();
        await Frames(2);

        // ---- Its own marks: a point and a distance of the person's own on it (kept in the test's own notes folder), drawn in the panel
        // with their names in its own units, the names taking no clicks; none of the scan on show's are there.
        string notes = _notesFolderOverride != null ? Path.Combine(NotesFolder(), other.Id + ".json") : "";
        string? notesBefore = notes.Length > 0 && File.Exists(notes) ? File.ReadAllText(notes) : null;
        bool marksWritten = false;
        if (notes.Length > 0 && onBone.Count >= 2 && !HasShownMarks(other) && HeldModelOf(other) is { Authoring: false })
        {
            double[] D(Vector3 v) => new double[] { v.X, v.Y, v.Z };
            (_, Vector3 a, Vector3 aWay) = onBone[0];
            (_, Vector3 b, _) = onBone[^1];
            ModelSettings own = ModelSettingsStore.Load(notes, out _);
            own.Annotations.Add(new Annotation { Id = "vp3-point", Kind = AnnotationKind.Point, Name = "Compared spot", Start = D(a), Normal = D(aWay.Normalized()) });
            own.Annotations.Add(new Annotation { Id = "vp3-distance", Kind = AnnotationKind.Distance, Name = "Across it", Colour = "#5b8def", Start = D(a), Normal = D(aWay.Normalized()), Path = new List<double[]> { D(a), D(b) } });
            Directory.CreateDirectory(Path.GetDirectoryName(notes)!);
            ModelSettingsStore.Save(notes, own);
            marksWritten = true;
        }
        _menuScan = other.Id;
        MenuChosen(ScanOpenInView);
        await Frames(3);
        ViewPanel? again = _viewPanels.Count == 1 ? _viewPanels[0] : null;
        HeldScan? heldAgain = HeldOf(again);
        bool readyAtOnce = heldAgain is { IsReady: true } && again!.Word == "";
        Check("view panels, another scan: opened again it is there at once, from the scans kept ready", readyAtOnce);
        if (again != null && heldAgain != null)
        {
            for (int i = 0; i < 600 && heldAgain.SurfaceTask != null; i++) await Frames(1);
            await Frames(3);
            List<Annotation> shown = heldAgain.Model is { } heldModel ? HeldFeatures(heldModel).Where(a => a.Shown).ToList() : new List<Annotation>();
            List<FeatureLabels.Entry> names = again.Labels.Entries.Where(e => !e.Minor).ToList();
            int marksDrawn = DrawnMeshes(heldAgain.Layer);
            Annotation? across = shown.FirstOrDefault(a => a.Kind == AnnotationKind.Distance);
            // Its figure as written in its own units (the scale in force set to its own for the moment, as when its names are written).
            string expected = "";
            if (across != null)
            {
                double before = Measure.ModelScale;
                Measure.ModelScale = heldAgain.Model?.Product.Scale?.Factor ?? 1.0;
                try { expected = Measure.Show(Measure.Length(across.Path)); }
                finally { Measure.ModelScale = before; }
            }
            bool figureInOwnUnits = across == null || again.Labels.Entries.Any(e => e.Id == across.Id && !e.Minor && e.Text == $"{across.Name}: {expected}");
            Check($"view panels, another scan: its {shown.Count} marks and measurements of its own are drawn in its panel ({marksDrawn} meshes) with their {names.Count} names, its figures in its own units; the names take no clicks; none of the scan on show's are there",
                (!marksWritten || shown.Count >= 2) && names.Count == heldAgain.Layer.LastEntries.Count(e => !e.Minor) && names.All(e => shown.Any(a => a.Id == e.Id))
                && (shown.Count == 0 || (marksDrawn > 0 && names.Count > 0 && again.MirrorCount == DrawnMeshes(heldAgain.Root!) + marksDrawn))
                && again.Labels.Fixed && names.All(e => !again.Labels._HasPoint(e.Box.GetCenter())) && !names.Any(e => _labels.Entries.Any(m => m.Id == e.Id))
                && figureInOwnUnits && System.Math.Abs(Measure.ModelScale - scaleBefore) < 1e-12);
            _panelForMenu = again;
            ViewPanelChosen(BarPanelMarks);
            await Frames(3);
            bool marksOff = again.MirrorCount == DrawnMeshes(heldAgain.Root!) && !again.Labels.Visible;
            ViewPanelChosen(BarPanelMarks);
            await Frames(3);
            Check("view panels, another scan: Show marks and measurements takes its marks out of its panel and puts them back",
                marksOff && again.MirrorCount == DrawnMeshes(heldAgain.Root!) + DrawnMeshes(heldAgain.Layer) && again.Labels.Visible && again.ShowsMarks);
            await Snapshot("viewpanels-10-another-scan");
        }

        // ---- Shown in the main view: the panels close and the scan comes straight from those kept ready.
        SelectInList(other.Id);
        bool atOnce = !ScanIsLoading && _specimenOnShow?.Id == other.Id;
        await ScanShown();
        await Frames(2);
        Check("view panels, another scan: shown in the main view, the panels close and the scan comes straight from those kept ready",
            atOnce && _viewPanels.Count == 0 && _heldScans.Count == 0 && _subject != null);
        // The test's own marks go, and the notes are left as they were.
        if (marksWritten)
        {
            if (notesBefore != null) File.WriteAllText(notes, notesBefore);
            else File.Delete(notes);
        }
    }

    /// <summary>
    /// VP-3c: a panel's own Display (answer, D-229). Its menu's
    /// Display is a submenu: As the main view (ticked as it opens), then
    /// Surface, Relief and Colour map, the panel's look ticked. A surface, a
    /// relief and a colour map of its own change that panel alone; its own
    /// map is worked out for it and laid over its scan, and the main view's
    /// map is left out of it unless it is the one it wants; As the main view
    /// follows the main view again. Duplicate keeps it. A section cuts the
    /// panel's own surface too. Another scan's panel draws it in the main
    /// view's surface as the main view, and its own surface and map uncut by
    /// the scan on show's section. Leaves the main view as it found it and no
    /// panel open.
    /// </summary>
    private async Task ViewPanelDisplaySelfTest(System.Action<string, bool> Check)
    {
        CloseEveryViewPanel();
        await Frames(2);
        if (_subject == null || _specimenOnShow == null || _pack == null)
        {
            Check("view panels, own display: a scan is on show", false);
            return;
        }
        (SurfaceMode surfaceWas, Relief reliefWas, ColourMap mapWas) = (_surfaceMode, _relief, _colourMap);
        SetSurfaceMode(SurfaceMode.AsScanned);
        SetRelief(Relief.Soft);
        SetColourMap(ColourMap.None);
        _rig.ResetView(snap: true);
        await Frames(3);
        ViewPanel? panel = NewPanelThisView();
        await Frames(3);
        if (panel == null)
        {
            Check("view panels, own display: a panel opens", false);
            return;
        }
        bool Mirrored(System.Func<MeshInstance3D, MeshInstance3D, bool> test) => _meshes.All(m => panel.MirrorOf(m) is { } copy && test(m, copy));
        List<MeshInstance3D> MainMapAids() => _meshes.Select(m => m.GetNodeOrNull<MeshInstance3D>(ColourMapName)).OfType<MeshInstance3D>().ToList();
        async Task<bool> Until(System.Func<bool> done, int frames = 60 * 120)
        {
            for (int i = 0; i < frames && !done(); i++) await Frames(1);
            await Frames(2);
            return done();
        }
        void Choose(ViewPanel which, int id)
        {
            _panelForMenu = which;
            ViewPanelChosen(id);
        }

        // ---- The submenu: As the main view ticked, the panel's look ticked under it; every line with a tooltip.
        OpenPanelMenu(panel, panel.MenuButton.GetGlobalRect().End);
        await Frames(2);
        BarLine displayLine = _bar.LinesOf(_panelMenu).Single(l => l.Id == BarPanelDisplay);
        _bar.Close();
        _panelForMenu = panel;
        List<BarLine> lines = PanelDisplayLines();
        List<string> words = lines.Where(l => l.Kind != LineKind.Gap).Select(l => l.Kind == LineKind.Heading ? "# " + l.Text : l.Text).ToList();
        Check("view panels, own display: a panel's Display is a submenu: As the main view (ticked as it opens), then Surface, Relief and Colour map with the panel's look ticked, each line with its tooltip",
            displayLine is { Kind: LineKind.Sub, Disabled: false } && displayLine.SubMenu == _panelDisplayMenu
            && words.SequenceEqual(new[] { "As the main view", "# Surface", "As scanned", "Plain bone", "See-through", "# Relief", "Off", "Soft", "Strong", "# Colour map", "None", "Curvature", "Thickness" })
            && lines.Single(l => l.Id == BarPanelAsMain) is { Kind: LineKind.Tick, On: true } && lines.Single(l => l.Id == BarPanelSurface + (int)SurfaceMode.AsScanned).On
            && lines.Single(l => l.Id == BarPanelRelief + (int)Relief.Soft).On && lines.Single(l => l.Id == BarPanelMap + (int)ColourMap.None).On
            && lines.Where(l => l.Kind != LineKind.Heading).All(l => !string.IsNullOrWhiteSpace(l.Tip))
            && Mirrored((m, c) => c.MaterialOverride == m.MaterialOverride));

        // ---- A surface and a relief of its own: that panel alone.
        Choose(panel, BarPanelSurface + (int)SurfaceMode.SeeThrough);
        Choose(panel, BarPanelRelief + (int)Relief.Strong);
        await Frames(3);
        Godot.Environment own = panel.OwnEnvironment;
        Check("view panels, own display: See-through and Strong chosen in a panel draw that panel alone as a see-through shell with strong relief; As the main view is off; the main view stays as scanned and soft",
            !DisplayOf(panel).AsMain && Mirrored((m, c) => c.MaterialOverride == SeeThroughMaterial() && c.CastShadow == GeometryInstance3D.ShadowCastingSetting.Off)
            && own.SsaoEnabled && Mathf.IsEqualApprox(own.SsaoIntensity, 24f) && Mathf.IsEqualApprox(own.SsaoPower, 2f)
            && _surfaceMode == SurfaceMode.AsScanned && _relief == Relief.Soft && _meshes.All(m => m.MaterialOverride != SeeThroughMaterial()) && Mathf.IsEqualApprox(_environment.SsaoIntensity, 8f));

        // ---- A section cuts the panel's own surface too.
        Choose(panel, BarPanelSurface + (int)SurfaceMode.PlainBone);
        Aabb box = MeasureBounds();
        if (SectionPlane.Of(SectionKind.Free, new double[] { 1, 0, 0 }, box.GetCenter().X) is { } plane)
        {
            SetSection(plane);
            await Frames(3);
            Check("view panels, own display: with a slice on, the panel's own Plain bone is cut as the main view's surface is (a slice is the scan's, in every view)",
                Mirrored((m, c) => c.MaterialOverride is ShaderMaterial cut && cut.Shader.Code.Contains("bones_cut_away")));
            SetSection(null);
            await Frames(2);
        }
        else Check("view panels, own display: a slice can be laid for the check", false);

        // ---- A colour map of its own: worked out for the panel and laid over its scan; the main view has none.
        Choose(panel, BarPanelMap + (int)ColourMap.Curvature);
        bool ownMap = await Until(() => panel.OwnMapCopies.Count() == _meshes.Count);
        Check($"view panels, own display: Colour map › Curvature in a panel lays a curvature map over its scan (meshes covered: {panel.OwnMapCopies.Count()}), worked out for it; the main view shows none",
            ownMap && panel.OwnMapCopies.All(c => Enumerable.Range(0, c.GetSurfaceOverrideMaterialCount()).All(s => c.GetSurfaceOverrideMaterial(s) is ShaderMaterial map && map.Shader == MapShader(map.Shader == _mapShaderSeeThrough)))
            && _colourMap == ColourMap.None && _mapDrawn == null && MainMapAids().Count == 0);
        await Snapshot("viewpanels-11-a-panel-with-its-own-display");

        // ---- The main view takes the same map: the panel draws the main view's (its own goes); then None in the panel leaves the main view's out.
        MapFigures? panelFigures = DisplayOf(panel).MapDrawn;
        SetColourMap(ColourMap.Curvature);
        bool mainMap = await Until(() => _mapDrawn != null && MainMapAids().Count == _meshes.Count);
        await Frames(3);
        // The main view took the panel's map rather than working it out again.
        bool drawsMains = mainMap && panelFigures != null && _mapDrawn == panelFigures && !panel.OwnMapCopies.Any() && MainMapAids().All(aid => panel.MirrorOf(aid) != null);
        Choose(panel, BarPanelMap + (int)ColourMap.None);
        await Frames(3);
        bool leavesMainsOut = MainMapAids().Count == _meshes.Count && MainMapAids().All(aid => panel.MirrorOf(aid) == null) && !panel.OwnMapCopies.Any();
        Check("view panels, own display: when the main view shows the same map the panel draws the main view's (worked out once); None in the panel leaves the main view's map out of it",
            drawsMains && leavesMainsOut);

        // ---- As the main view again: it follows the main view.
        Choose(panel, BarPanelAsMain);
        await Frames(3);
        Check("view panels, own display: As the main view again draws the panel as the main view: its surface, its map and its relief",
            DisplayOf(panel).AsMain && Mirrored((m, c) => c.MaterialOverride == m.MaterialOverride) && MainMapAids().All(aid => panel.MirrorOf(aid) != null)
            && Mathf.IsEqualApprox(panel.OwnEnvironment.SsaoIntensity, _environment.SsaoIntensity) && panel.OwnEnvironment.SsaoEnabled == _environment.SsaoEnabled);
        SetColourMap(ColourMap.None);
        await Frames(3);

        // ---- Duplicate keeps the panel's display.
        Choose(panel, BarPanelSurface + (int)SurfaceMode.PlainBone);
        Choose(panel, BarPanelDuplicate);
        await Frames(3);
        ViewPanel? copy = _viewPanels.Count == 2 ? _viewPanels[1] : null;
        Check("view panels, own display: Duplicate keeps the panel's own display",
            copy != null && DisplayOf(copy) is { AsMain: false, Surface: SurfaceMode.PlainBone } && _meshes.All(m => copy.MirrorOf(m)?.MaterialOverride == PlainForPanels()));
        CloseEveryViewPanel();
        await Frames(2);

        // ---- Another scan's panel: the main view's surface as the main view; its own surface and map never cut by the scan on show's section.
        Specimen? other = _pack.Specimens.FirstOrDefault(s => s.Id != _specimenOnShow.Id && !_pack.IsOwn(s) && File.Exists(ScanFileOf(_pack, s)));
        ViewPanel? beside = other != null ? OpenIntoExistingView(other.Id) : null;
        HeldScan? held = HeldOf(beside);
        if (beside != null && held != null && await Until(() => held.IsReady))
        {
            SetSurfaceMode(SurfaceMode.PlainBone);
            await Frames(3);
            bool asMain = held.Meshes.All(m => beside.MirrorOf(m)?.MaterialOverride == PlainForPanels());
            SetSurfaceMode(SurfaceMode.AsScanned);
            Choose(beside, BarPanelSurface + (int)SurfaceMode.SeeThrough);
            Aabb mainBox = MeasureBounds();
            if (SectionPlane.Of(SectionKind.Free, new double[] { 1, 0, 0 }, mainBox.GetCenter().X) is { } cut) SetSection(cut);
            await Frames(3);
            bool whole = held.Meshes.All(m => beside.MirrorOf(m)?.MaterialOverride is ShaderMaterial shell && shell == SeeThroughMaterial(cut: false) && !shell.Shader.Code.Contains("bones_cut_away"));
            Choose(beside, BarPanelMap + (int)ColourMap.Curvature);
            bool itsMap = await Until(() => beside.OwnMapCopies.Count() == held.Meshes.Count);
            bool mapWhole = itsMap && beside.OwnMapCopies.All(c => Enumerable.Range(0, c.GetSurfaceOverrideMaterialCount())
                .All(s => c.GetSurfaceOverrideMaterial(s) is ShaderMaterial map && !map.Shader.Code.Contains("bones_cut_away")));
            Check("view panels, own display: another scan's panel draws it in the main view's surface as the main view; its own See-through and colour map are never cut by the scan on show's slice",
                asMain && whole && mapWhole && _colourMap == ColourMap.None);
            await Snapshot("viewpanels-12-another-scan-with-its-own-map");
            SetSection(null);
        }
        else Check("view panels, own display: another scan opens beside the one on show", false);
        CloseEveryViewPanel();
        SetSurfaceMode(surfaceWas);
        SetRelief(reliefWas);
        SetColourMap(mapWas);
        await Frames(3);
    }

    /// <summary>
    /// VP-4: the panels kept (answer 3, D-221). The open panels as
    /// they are kept (scan, name, view, link and its turning relative to the
    /// main view's, marks, own display, place, the one in use); the window's
    /// layout keeping them through its file, Between runs › Start without
    /// keeping none; read at start, they wait for their scan and open again
    /// as kept, another scan read again; dropped when another scan is shown
    /// first; the layout written again only once they have stood still. A
    /// bookmark keeps them: going to it opens them in place of those open,
    /// the linked one keeping its side as the main view glides back; one with
    /// none leaves the open ones; Update to the view on show takes them. A
    /// panel's menu › Bookmark this panel's view (of the scan on show and of
    /// another scan, with its picture from the panel) and Picture of this
    /// panel…. Ends with the other scan on show, no panel open and the
    /// bookmarks as they were.
    /// </summary>
    private async Task ViewPanelKeptSelfTest(System.Action<string, bool> Check)
    {
        CloseEveryViewPanel();
        await Frames(2);
        if (_pack == null || _specimenOnShow == null || _subject == null)
        {
            Check("view panels, kept: a scan is on show", false);
            return;
        }
        Specimen mainScan = _specimenOnShow;
        Specimen? other = _pack.Specimens.FirstOrDefault(s => s.Id != mainScan.Id && !_pack.IsOwn(s) && File.Exists(ScanFileOf(_pack, s)));
        if (other == null)
        {
            Check("view panels, kept: the pack holds another scan to open beside the one on show", false);
            return;
        }
        // Bookmarks made here go to a file of the test's own when no test file is in use (never the person's), and are taken away at the end.
        string folder = Path.Combine(Path.GetTempPath(), "bones-selftest-kept-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string? bookmarksFileBefore = _bookmarksFileOverride;
        _bookmarksFileOverride ??= Path.Combine(folder, "bookmarks.json");
        HashSet<string> bookmarksBefore = _bookmarks.Bookmarks.Select(b => b.Id).ToHashSet();
        try
        {
            await ViewPanelKeptSelfTestBody(Check, mainScan, other, folder);
        }
        finally
        {
            _bookmarks.Remove(_bookmarks.Bookmarks.Where(b => !bookmarksBefore.Contains(b.Id)).Select(b => b.Id).ToList());
            SaveBookmarks();
            _bookmarksPanel.Refresh();
            _bookmarksFileOverride = bookmarksFileBefore;
            _panelsToRestore = null;
            _panelsBetweenRuns = true;
            if (_pictureWindow != null) _pictureWindow.Hide();
            _pictureForPanel = null;
            try { Directory.Delete(folder, recursive: true); } catch (System.Exception) { }
        }
    }

    private async Task ViewPanelKeptSelfTestBody(System.Action<string, bool> Check, Specimen mainScan, Specimen other, string folder)
    {
        async Task Settled()
        {
            for (int i = 0; i < 600 && (_rig.IsMoving || _viewPanels.Any(p => p.Rig.IsMoving)); i++) await Frames(1);
            await Frames(2);
        }
        async Task<bool> HeldReady(ViewPanel? panel)
        {
            for (int i = 0; i < 60 * 120 && HeldOf(panel) is { IsReady: false, Problem.Length: 0 }; i++) await Frames(1);
            await Frames(2);
            return HeldOf(panel) is { IsReady: true };
        }
        // The angle between two turnings, worked out in double precision from both made of length one (the engine's own angle between a
        // turning and itself can come out as much as a thousandth of a radian).
        static float Angle(double[] q, Quaternion r)
        {
            double[] s = { r.X, r.Y, r.Z, r.W };
            double lq = System.Math.Sqrt(q.Sum(x => x * x)), ls = System.Math.Sqrt(s.Sum(x => x * x));
            double dot = System.Math.Abs(Enumerable.Range(0, 4).Sum(i => q[i] * s[i])) / System.Math.Max(lq * ls, 1e-12);
            return (float)(2.0 * System.Math.Acos(System.Math.Min(1.0, dot)));
        }
        // Two kept panels alike, to within what the eye could tell (a view gone through the engine's single precision).
        bool Alike(KeptPanel a, KeptPanel b)
        {
            float reach = Mathf.Max(_subjectRadius, 1e-3f) * 1e-3f;
            return a.Scan == b.Scan && a.Name == b.Name && a.Named == b.Named && a.Linked == b.Linked && a.Marks == b.Marks && a.OwnDisplay == b.OwnDisplay
                && a.Surface == b.Surface && a.Relief == b.Relief && a.Map == b.Map && a.InUse == b.InUse
                && Angle(a.Orientation, new Quaternion((float)b.Orientation[0], (float)b.Orientation[1], (float)b.Orientation[2], (float)b.Orientation[3])) < 2e-3f
                && System.Math.Abs(a.Distance - b.Distance) <= System.Math.Max(a.Distance, 1e-6) * 1e-3
                && Enumerable.Range(0, 3).All(k => System.Math.Abs(a.Centre[k] - b.Centre[k]) <= System.Math.Max(reach, a.Distance * 1e-3))
                && Enumerable.Range(0, 4).All(k => System.Math.Abs(a.Place[k] - b.Place[k]) < 2e-3);
        }
        bool AllAlike(IReadOnlyList<KeptPanel> a, IReadOnlyList<KeptPanel> b)
        {
            bool alike = a.Count == b.Count && Enumerable.Range(0, a.Count).All(i => Alike(a[i], b[i]));
            // Where they differ, said, for finding why.
            if (!alike)
                for (int i = 0; i < System.Math.Min(a.Count, b.Count); i++)
                    if (!Alike(a[i], b[i]))
                        GD.Print($"  panel {i} differs: {KeptPanels.ToText(new[] { a[i] })}\n    from {KeptPanels.ToText(new[] { b[i] })}");
            return alike;
        }

        // ---- Three panels: one from behind, named by the person, turning with the main view, with a display of its own; one of the view
        // as it is, turned and zoomed by hand, its marks off, the one in use; and one of another scan, to compare.
        _rig.ResetView(snap: true);
        await Frames(3);
        ViewPanel? behind = NewPanelFromSide(1);
        ViewPanel? close = NewPanelThisView();
        ViewPanel? beside = OpenIntoExistingView(other.Id);
        if (behind == null || close == null || beside == null || !await HeldReady(beside))
        {
            Check("view panels, kept: three panels open, one of them of another scan", false);
            CloseEveryViewPanel();
            return;
        }
        Vector2 room = _viewPanelLayer.Size;
        behind.SetTitle("Behind, kept", byPerson: true);
        behind.SetLinked(true);
        _panelForMenu = behind;
        ViewPanelChosen(BarPanelSurface + (int)SurfaceMode.PlainBone);
        ViewPanelChosen(BarPanelRelief + (int)Relief.Strong);
        behind.Place(new Rect2(room.X * 0.5f, room.Y * 0.06f, Mathf.Min(300f, room.X * 0.45f), Mathf.Min(240f, room.Y * 0.4f)));
        close.Rig.OrbitBy(new Vector2(60f, -40f));
        close.Rig.ZoomBy(0.7f);
        close.ShowsMarks = false;
        close.Place(new Rect2(room.X * 0.04f, room.Y * 0.5f, Mathf.Min(260f, room.X * 0.4f), Mathf.Min(220f, room.Y * 0.4f)));
        beside.Rig.OrbitBy(new Vector2(-80f, 20f));
        beside.Place(new Rect2(room.X * 0.3f, room.Y * 0.3f, Mathf.Min(280f, room.X * 0.4f), Mathf.Min(230f, room.Y * 0.4f)));
        UsePanel(close);
        _rig.OrbitBy(new Vector2(30f, 10f));
        await Settled();

        // ---- As they are kept.
        List<KeptPanel> kept = KeepPanels();
        Quaternion behindTurn = behind.Rig.Orientation, closeTurn = close.Rig.Orientation;
        double[] Share(ViewPanel p) => new double[] { p.Position.X / room.X, p.Position.Y / room.Y, p.Size.X / room.X, p.Size.Y / room.Y };
        bool placesKept = kept.Count == 3 && Enumerable.Range(0, 4).All(k => System.Math.Abs(kept[0].Place[k] - Share(behind)[k]) < 1e-4 && System.Math.Abs(kept[1].Place[k] - Share(close)[k]) < 1e-4);
        Check("view panels, kept: each open panel is kept in the order opened: its scan (another scan's by its id), its name (the person's own marked so), its view, its link with its turning relative to the main view's, its marks, its own display, its place as shares of the view, and the one in use",
            kept.Count == 3 && placesKept
            && kept[0] is { Scan: "", Name: "Behind, kept", Named: true, Linked: true, Marks: true, OwnDisplay: true, Surface: "plain", Relief: "strong", Map: "none", InUse: false }
            && Angle(kept[0].Orientation, behindTurn) < 1e-4f && Angle(kept[0].Relation, (_rig.Orientation.Inverse() * behindTurn).Normalized()) < 1e-3f
            && kept[1] is { Scan: "", Named: false, Linked: false, Marks: false, OwnDisplay: false, Surface: "", InUse: true } && Angle(kept[1].Orientation, closeTurn) < 1e-4f
            && System.Math.Abs(kept[1].Distance - close.Rig.Distance) < close.Rig.Distance * 1e-5
            && kept[2].Scan == other.Id && kept[2].Name == beside.Title && Angle(kept[2].Orientation, beside.Rig.Orientation) < 1e-4f);

        // ---- The window's layout keeps them for the scan on show, through its file; Between runs › Start without keeps none.
        ConfigFile layout = LayoutNow();
        string layoutFile = Path.Combine(folder, "layout.cfg");
        layout.Save(layoutFile);
        ConfigFile readBack = new();
        bool fileRead = readBack.Load(layoutFile) == Error.Ok;
        Check("view panels, kept: the window's layout keeps them, for the scan on show (Between runs: Keep them, as Bones starts), and they come back through its file",
            fileRead && readBack.GetValue("panels", "between_runs", "").AsString() == "keep" && readBack.GetValue("panels", "scan", "").AsString() == mainScan.Id
            && AllAlike(KeptPanels.FromText(readBack.GetValue("panels", "kept", "").AsString()), kept));
        _panelsBetweenRuns = false;
        ConfigFile without = LayoutNow();
        _panelsBetweenRuns = true;
        Check("view panels, kept: Between runs › Start without (P1-prefs; its line comes with Preferences, VP-5) keeps none",
            without.GetValue("panels", "between_runs", "").AsString() == "start-without" && without.GetValue("panels", "kept", "x").AsString() == "" && without.GetValue("panels", "scan", "x").AsString() == "");
        // The layout is written again once the panels differ from what it holds and have stood still a second, not at each frame of a turn.
        (string keptText, string seenText, ulong seenAt) = (_panelsKeptText, _panelsSeenText, _panelsSeenAt);
        _panelsKeptText = "a";
        _panelsSeenText = "";
        bool due = !PanelsLayoutDue("b", 10_000) && !PanelsLayoutDue("b", 10_500) && PanelsLayoutDue("b", 11_100)
            && !PanelsLayoutDue("c", 11_200) && !PanelsLayoutDue("c", 11_700) && PanelsLayoutDue("c", 12_300) && !PanelsLayoutDue("a", 12_400) && !PanelsLayoutDue("a", 14_000);
        (_panelsKeptText, _panelsSeenText, _panelsSeenAt) = (keptText, seenText, seenAt);
        Check("view panels, kept: the layout is written again once the panels have changed and stood still a second, not while they move, nor when they are as it holds them", due);

        // ---- At start: read from the layout, they wait for their scan to be on show and the view to be laid out, then open again as kept.
        CloseEveryViewPanel();
        await Frames(2);
        ReadKeptPanels(readBack);
        bool waited = _panelsToRestore is { } waiting && waiting.Scan == mainScan.Id && _viewPanels.Count == 0;
        await Frames(1);
        bool stillWaiting = _panelsToRestore != null && _viewPanels.Count == 0;
        for (int i = 0; i < 60 && _panelsToRestore != null; i++) await Frames(1);
        ViewPanel? besideAgain = _viewPanels.FirstOrDefault(p => HeldOf(p) != null);
        bool readAgain = await HeldReady(besideAgain);
        await Settled();
        List<KeptPanel> reopened = KeepPanels();
        Check($"view panels, kept: read from the layout at start, they wait a few frames for their scan and the view, then open again as kept: names, views, the link keeping its side, marks, display, places and the one in use; the other scan read again ({reopened.Count} open)",
            waited && stillWaiting && _panelsToRestore == null && readAgain && AllAlike(reopened, kept) && _viewPanels[0].NamedByPerson && _viewPanels[0].Linked
            && DisplayOf(_viewPanels[0]) is { AsMain: false, Surface: SurfaceMode.PlainBone, Relief: Relief.Strong } && !_viewPanels[1].ShowsMarks && _panelInUse == _viewPanels[1]);
        await Snapshot("viewpanels-13-kept-and-opened-again");
        // Kept for another scan: dropped when another is on show first, nothing opened.
        ConfigFile forAnother = new();
        forAnother.SetValue("panels", "scan", other.Id);
        forAnother.SetValue("panels", "kept", KeptPanels.ToText(kept));
        ReadKeptPanels(forAnother);
        await Frames(4);
        Check("view panels, kept: kept for another scan, they are dropped when another scan is on show first, and nothing opens",
            _panelsToRestore == null && _viewPanels.Count == 3);

        // ---- A bookmark keeps them: Bookmark this view (Ctrl+D) keeps the panels open with the view.
        Bookmark? withPanels = AddBookmark();
        await Frames(2);
        TreeItem? row = null;
        TreeItem? Find(TreeItem? item, string id)
        {
            for (; item != null; item = item.GetNext())
            {
                if (item.GetMetadata(0).AsString() == id) return item;
                if (Find(item.GetFirstChild(), id) is { } below) return below;
            }
            return null;
        }
        if (withPanels != null) row = Find(_bookmarksPanel.List.GetRoot()?.GetFirstChild(), withPanels.Id);
        Check("view panels, kept: Bookmark this view (Ctrl+D) keeps the three panels open with the view; the bookmark's tooltip in the list says so",
            withPanels != null && AllAlike(withPanels.Panels, KeepPanels()) && row != null && row.GetTooltipText(0).Contains("With 3 view panels"));
        if (withPanels == null) return;
        double[] markTurn = withPanels.Orientation;

        // ---- Going to it: its panels open in place of those open; the linked one keeps its side as the main view glides back.
        CloseEveryViewPanel();
        NewPanelThisView();
        _rig.OrbitBy(new Vector2(220f, -60f));
        await Settled();
        bool before = _viewPanels.Count == 1;
        GoToBookmark(withPanels.Id);
        await Frames(1);
        bool openedAtOnce = _viewPanels.Count == 3;
        readAgain = await HeldReady(_viewPanels.FirstOrDefault(p => HeldOf(p) != null));
        await Settled();
        Check("view panels, kept: going to the bookmark opens its three panels in place of those open, as kept; the one turning with the main view keeps its side as the main view glides back to the bookmark's view",
            before && openedAtOnce && readAgain && Angle(markTurn, _rig.Orientation) < 1e-3f && AllAlike(KeepPanels(), withPanels.Panels)
            && Angle(withPanels.Panels[0].Orientation, _viewPanels[0].Rig.Orientation) < 2e-3f);

        // ---- One kept with no panels leaves the open ones as they are; Update to the view on show takes the panels open now.
        Bookmark bare = _bookmarks.Add("No panels", mainScan.Id, markTurn, withPanels.Distance, withPanels.Centre, surface: withPanels.Surface);
        _bookmarksPanel.Refresh();
        GoToBookmark(bare.Id);
        await Settled();
        bool leftOpen = _viewPanels.Count == 3 && bare.Panels.Count == 0;
        _bookmarksPanel.Select(bare.Id);
        bool updated = _bookmarksPanel.ReplaceSelected() && bare.Panels.Count == 3;
        CloseEveryViewPanel();
        _bookmarksPanel.Select(bare.Id);
        bool updatedToNone = _bookmarksPanel.ReplaceSelected() && bare.Panels.Count == 0;
        Check("view panels, kept: a bookmark kept with no panels leaves the panels open as they are; Update to the view on show takes the panels open then, or none",
            leftOpen && updated && updatedToNone);
        GoToBookmark(withPanels.Id);
        await Frames(2);
        await HeldReady(_viewPanels.FirstOrDefault(p => HeldOf(p) != null));
        await Settled();
        behind = _viewPanels.Count == 3 ? _viewPanels[0] : null;
        beside = _viewPanels.Count == 3 ? _viewPanels[2] : null;
        if (behind == null || beside == null || HeldOf(beside) is not { } held)
        {
            Check("view panels, kept: the bookmark's panels open again", false);
            return;
        }

        // ---- A panel's menu › Bookmark this panel's view: the scan as the panel sees it, with its own surface and the section on; no panels.
        _bar.Close();
        OpenPanelMenu(behind, behind.MenuButton.GetGlobalRect().End);
        await Frames(2);
        IReadOnlyList<BarLine> lines = _bar.LinesOf(_panelMenu);
        bool linesReady = new[] { BarPanelBookmark, BarPanelPicture }.All(id => lines.Single(l => l.Id == id) is { Disabled: false } line && line.Tip.Length > 40);
        _bar.Close();
        Aabb box = MeasureBounds();
        SectionPlane? plane = SectionPlane.Of(SectionKind.Free, new double[] { 1, 0, 0 }, box.GetCenter().X);
        if (plane != null) SetSection(plane);
        await Frames(2);
        string planeWord = SectionWord();
        int markCount = _bookmarks.Bookmarks.Count;
        _panelForMenu = behind;
        ViewPanelChosen(BarPanelBookmark);
        await Frames(1);
        Bookmark? fromPanel = _bookmarks.Bookmarks.Count == markCount + 1 ? _bookmarks.Bookmarks[^1] : null;
        Vector3 behindCentre = behind.Rig.ViewCentre;
        Check($"view panels, kept: a panel's menu offers Bookmark this panel's view and Picture of this panel…; the bookmark keeps the scan as the panel sees it: its turn, zoom and centre, its own surface (plain bone) and the slice on; no panels; named by the bone and the panel ('{fromPanel?.Name}')",
            linesReady && plane != null && planeWord.Length > 0 && fromPanel != null && fromPanel.Scan == mainScan.Id && Angle(fromPanel.Orientation, behind.Rig.Orientation) < 1e-4f
            && System.Math.Abs(fromPanel.Distance - behind.Rig.Distance) < behind.Rig.Distance * 1e-5 && V(fromPanel.Centre).DistanceTo(behindCentre) < _subjectRadius * 1e-4f
            && fromPanel.Surface == BookmarkSurface.PlainBone && fromPanel.Section == planeWord && fromPanel.Panels.Count == 0 && fromPanel.Name.EndsWith("Behind, kept"));
        // Its picture is taken from the panel, where there is a window to take it from.
        string pictureFile = fromPanel != null ? BookmarkPictures.FileFor(BookmarksFile(), fromPanel.Id) : "";
        for (int i = 0; i < 300 && DisplayServer.GetName() != "headless" && pictureFile.Length > 0 && !File.Exists(pictureFile); i++) await Frames(1);
        await Frames(2);
        bool noViewLeft = !behind.View.GetChildren().OfType<SubViewport>().Any();
        if (DisplayServer.GetName() == "headless")
            Check("view panels, kept: with no window to take a picture from, the panel's bookmark is kept without one", pictureFile.Length > 0 && !File.Exists(pictureFile) && noViewLeft);
        else
            Check("view panels, kept: the panel's bookmark takes its small picture from the panel, and the view drawn for it goes",
                File.Exists(pictureFile) && BookmarkPicture(fromPanel!.Id) is { } small && small.GetWidth() == BookmarkPictureWidth && noViewLeft);
        SetSection(null);
        await Frames(2);

        // Of another scan's panel: that scan and the panel's view, never a section.
        _panelForMenu = beside;
        ViewPanelChosen(BarPanelBookmark);
        await Frames(1);
        Bookmark? fromOther = _bookmarks.Bookmarks[^1] is { } last && last.Scan == other.Id ? last : null;
        Check("view panels, kept: Bookmark this panel's view on a panel of another scan keeps that scan, seen as the panel sees it, with no slice",
            fromOther != null && Angle(fromOther.Orientation, beside.Rig.Orientation) < 1e-4f && System.Math.Abs(fromOther.Distance - beside.Rig.Distance) < beside.Rig.Distance * 1e-5
            && fromOther.Section == "" && fromOther.Panels.Count == 0 && _pack!.BoneById(other.Bone) is { } otherBone && fromOther.Name.StartsWith(_pack.BoneDisplayName(otherBone)));

        // ---- Picture of this panel…: the window of choices for that panel, its own size first; the picture made from the panel's eye.
        _panelForMenu = behind;
        ViewPanelChosen(BarPanelPicture);
        await Frames(2);
        Vector2I panelSize = new(Mathf.RoundToInt(behind.Body.Size.X), Mathf.RoundToInt(behind.Body.Size.Y));
        bool windowForPanel = _pictureWindow is { Visible: true } && _pictureForPanel == behind && _pictureTitle.Text.Contains(behind.Title)
            && _pictureWindow.Title == "Save a picture of this panel" && _pictureSizes.Count == 4 && _pictureSizes.ButtonAt(0).Text == $"{panelSize.X} × {panelSize.Y} (the panel)"
            && (_pictureSizeChosen != 0 || PictureChoices().Size == panelSize);
        _pictureWindow?.Hide();
        Transform3D mainEye = _rig.Camera.GlobalTransform;
        Image? panelPicture = await PictureOfPanel(behind, new PictureOptions(new Vector2I(640, 480), PictureBackground.White, ScaleBar: true, Caption: true));
        Image? otherPicture = await PictureOfPanel(beside, new PictureOptions(new Vector2I(400, 300), PictureBackground.Black, ScaleBar: false, Caption: false));
        await Frames(2);
        bool nothingLeft = !behind.View.GetChildren().OfType<SubViewport>().Any() && !beside.View.GetChildren().OfType<SubViewport>().Any();
        if (DisplayServer.GetName() == "headless")
            Check("view panels, kept: Picture of this panel… opens the window of choices for that panel (its own size first); with no window to draw with, no picture is made, nothing left behind",
                windowForPanel && panelPicture == null && otherPicture == null && nothingLeft);
        else
        {
            static int SomethingIn(Image image, Rect2I part, Color from)
            {
                int count = 0;
                for (int y = part.Position.Y; y < part.End.Y; y += 2)
                    for (int x = part.Position.X; x < part.End.X; x += 2)
                    {
                        Color c = image.GetPixel(x, y);
                        if (Mathf.Abs(c.R - from.R) + Mathf.Abs(c.G - from.G) + Mathf.Abs(c.B - from.B) > 0.15f && c.A > 0.5f) count++;
                    }
                return count;
            }
            int boneDrawn = panelPicture != null ? SomethingIn(panelPicture, new Rect2I(120, 40, 400, 300), Colors.White) : 0;
            int footInk = panelPicture != null ? SomethingIn(panelPicture, new Rect2I(0, 400, 640, 80), Colors.White) : 0;
            int otherDrawn = otherPicture != null ? SomethingIn(otherPicture, new Rect2I(80, 60, 240, 180), Colors.Black) : 0;
            Check($"view panels, kept: Picture of this panel… opens the window of choices for that panel (its own size first) and makes a picture of what the panel shows, the size asked, from its own eye ({boneDrawn} pixels of bone, {footInk} of scale bar and caption; another scan's {otherDrawn}); the main view's eye untouched, nothing left behind",
                windowForPanel && panelPicture is { } made && made.GetWidth() == 640 && made.GetHeight() == 480 && made.GetPixel(2, 2).IsEqualApprox(Colors.White) && boneDrawn > 200 && footInk > 100
                && otherPicture is { } made2 && made2.GetWidth() == 400 && otherDrawn > 100 && _rig.Camera.GlobalTransform.IsEqualApprox(mainEye) && nothingLeft);
            if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--screenshots="))?["--screenshots=".Length..] is { Length: > 0 } pictureFolder)
            {
                SavePicture(panelPicture, Path.Combine(pictureFolder, "viewpanels-14-picture-of-a-panel.png"));
                SavePicture(otherPicture, Path.Combine(pictureFolder, "viewpanels-15-picture-of-another-scans-panel.png"));
            }
        }

        // ---- Going to the other scan's panel bookmark: that scan in the main view, as the panel showed it; the panels close.
        if (fromOther != null)
        {
            GoToBookmark(fromOther.Id);
            await ScanShown();
            await Settled();
            Check("view panels, kept: going to the bookmark of another scan's panel shows that scan in the main view as the panel showed it, and the panels close",
                _specimenOnShow?.Id == other.Id && Angle(fromOther.Orientation, _rig.Orientation) < 1e-3f && _viewPanels.Count == 0);
        }
        CloseEveryViewPanel();
        await Frames(2);
    }

    /// <summary>For the test: a panel of another scan seen again as it first was (framed whole, from its starting view).</summary>
    private void StartPanelOnAgain(ViewPanel panel, HeldScan held)
    {
        _panelsWaiting[panel] = null;
        StartPanelOn(panel, held);
    }

    /// <summary>For tests: how many meshes under a node a view panel draws again (as its mirrors walk it: not under a collision body).</summary>
    private static int DrawnMeshes(Node node) =>
        (node is MeshInstance3D { Mesh: not null } ? 1 : 0) + node.GetChildren().Where(c => c is not StaticBody3D).Sum(DrawnMeshes);

    /// <summary>For tests: a drag with the left button from one place of the window to another, in a few steps, as a person would.</summary>
    private async Task DragOnScreen(Vector2 from, Vector2 to, int steps = 6)
    {
        Viewport window = GetViewport();
        window.PushInput(new InputEventMouseMotion { Position = from, GlobalPosition = from }, inLocalCoords: true);
        window.PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = from, GlobalPosition = from, ButtonMask = MouseButtonMask.Left }, inLocalCoords: true);
        await Frames(1);
        Vector2 at = from;
        for (int i = 1; i <= steps; i++)
        {
            Vector2 next = from.Lerp(to, i / (float)steps);
            window.PushInput(new InputEventMouseMotion { Position = next, GlobalPosition = next, Relative = next - at, ButtonMask = MouseButtonMask.Left }, inLocalCoords: true);
            at = next;
            await Frames(1);
        }
        window.PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = to, GlobalPosition = to }, inLocalCoords: true);
        await Frames(2);
    }
}
