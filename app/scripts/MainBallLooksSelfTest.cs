// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bones.Ui;
using Bones.View;
using Godot;

namespace Bones;

/// <summary>
/// The self-test of the three looks of the turning ball and the light (VP-6,
/// page P1-ball): chosen in Preferences › Window (the globe as Bones starts),
/// drawn at once, kept with the window's layout and put back with its
/// section; in each look the ball works as it did (dragged it turns the
/// scan, an end pressed looks at that side, the ring dragged rolls it) and
/// its ring lights under the pointer and, clicked, flips the scan over from
/// that side; the view cube's face, edge and corner each look from there;
/// the light's slider (the globe's and the view cube's look) and its dial
/// (the clean rings') move the same light. Run from the view panels' part,
/// with a scan on show; leaves the look, the light and the view as it found
/// them.
/// </summary>
public partial class Main
{
    private async Task BallLooksSelfTest(System.Action<string, bool> Check)
    {
        if (_subject == null)
        {
            Check("looks: a scan is on show", false);
            return;
        }
        (BallLook look, Vector3 light, float level, bool folded, PreferencePart part, int limit, bool linked, bool between)
            was = (_ballLook, _lightDirection, _lightLevel, _lightFold.Folded, _prefsPart, _viewPanelLimit, _newPanelsLinked, _panelsBetweenRuns);
        string folder = Path.Combine(Path.GetTempPath(), "bones-selftest-looks-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            await BallLooksSelfTestBody(Check, folder);
        }
        finally
        {
            _prefsWindow?.Hide();
            _prefsPart = was.part;
            _viewPanelLimit = was.limit;
            _newPanelsLinked = was.linked;
            _panelsBetweenRuns = was.between;
            SetBallLook(was.look);
            SetLight(was.light);
            SetLightLevel(was.level);
            _lightFold.Folded = was.folded;
            _rig.ResetView(snap: true);
            UpdateStatus();
            try { Directory.Delete(folder, recursive: true); } catch (System.Exception) { }
        }
        await Frames(2);
        Check("looks: the look, the light and the view are left as they were found",
            _ballLook == was.look && _gizmo.Look == was.look && _lightBall.Look == was.look && _lightDirection.DistanceTo(was.light) < 1e-4f && Mathf.Abs(_lightLevel - was.level) < 1e-4f
            && _lightFold.Folded == was.folded && _prefsWindow is not { Visible: true });
    }

    private async Task BallLooksSelfTestBody(System.Action<string, bool> Check, string folder)
    {
        _lightFold.Folded = false;
        SetBallLook(BallLook.Globe);
        SetLight(DefaultLight);
        SetLightLevel(1f);
        Vector3 LightInView() => _rig.Camera.GlobalBasis.Inverse() * _keyLight.GlobalBasis.Z;
        void LightPress(Vector2 at, bool twice = false) =>
            _lightBall._GuiInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, DoubleClick = twice, Position = at });
        void LightDrag(Vector2 at) => _lightBall._GuiInput(new InputEventMouseMotion { ButtonMask = MouseButtonMask.Left, Position = at });
        void LightRelease(Vector2 at) => _lightBall._GuiInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = at });

        // ---- Chosen in Preferences › Window: the globe as Bones starts; drawn at once; kept with the layout; put back with the section.
        OpenPreferences(PreferencePart.Window);
        await Frames(3);
        if (_prefsPage.FindChild("BallLook", true, false) is not ChoiceRow row)
        {
            Check("looks: Preferences › Window has their line", false);
            return;
        }
        List<string> names = Enumerable.Range(0, row.Count).Select(i => row.ButtonAt(i).Text).ToList();
        bool headed = EveryNodeUnder(_prefsPage).OfType<Label>().Any(l => l.Text == "The turning ball and the light")
            && _prefsPage.FindChild("BallLookRow", true, false)?.FindChild("Name", true, false) is Label { Text: "Their look" };
        bool asStarted = row.On == 0 && _gizmo.Look == BallLook.Globe && _lightBall.Look == BallLook.Globe && !_lightRow.Visible;
        row.ButtonAt(1).EmitSignal(BaseButton.SignalName.Pressed);
        bool rings = _ballLook == BallLook.CleanRings && _gizmo.Look == BallLook.CleanRings && _lightBall.Look == BallLook.CleanRings && _lightRow.Visible && row.On == 1
            && LayoutNow().GetValue("view", "ball_look", "").AsString() == "clean rings";
        row.ButtonAt(2).EmitSignal(BaseButton.SignalName.Pressed);
        bool cube = _ballLook == BallLook.ViewCube && _gizmo.Look == BallLook.ViewCube && _lightBall.Look == BallLook.ViewCube && !_lightRow.Visible && row.On == 2
            && LayoutNow().GetValue("view", "ball_look", "").AsString() == "view cube";
        await Snapshot("looks-0-preferences-window");
        string layoutFile = Path.Combine(folder, "layout.cfg");
        LayoutNow().Save(layoutFile);
        SetBallLook(BallLook.Globe);
        ConfigFile readBack = new();
        bool read = readBack.Load(layoutFile) == Error.Ok;
        ReadPreferences(readBack);
        bool kept = read && _ballLook == BallLook.ViewCube && _gizmo.Look == BallLook.ViewCube && _lightBall.Look == BallLook.ViewCube;
        readBack.SetValue("view", "ball_look", "one not known");
        ReadPreferences(readBack);
        bool notKnown = _ballLook == BallLook.Globe;
        SetBallLook(BallLook.CleanRings);
        ShowPreferencePart(PreferencePart.Window);
        _prefsBack.EmitSignal(BaseButton.SignalName.Pressed);
        bool back = _ballLook == BallLook.Globe && _gizmo.Look == BallLook.Globe && (_prefsPage.FindChild("BallLook", true, false) as ChoiceRow)?.On == 0
            && _prefsBack.TooltipText.Contains("the turning ball and the light as the globe");
        Check("looks: Preferences › Window has 'The turning ball and the light', Their look: Globe, Clean rings or View cube (page P1-ball), the globe as Bones starts; the one chosen is drawn at once, the ball and the light alike; it is kept with the window's layout and read back from its file (one not known is the globe); Put them back gives the globe",
            headed && names.SequenceEqual(new[] { "Globe", "Clean rings", "View cube" }) && asStarted && rings && cube && kept && notKnown && back);
        _prefsWindow!.Hide();
        await Frames(2);

        // ---- The ball's ends, in the two looks that have them: found under the pointer; one pressed looks at that side.
        async Task<bool> EndsWork()
        {
            _rig.ResetView(snap: true);
            await ViewSettled();
            _gizmo.SetCamera(_rig.ViewBasis);
            List<int> inSight = Enumerable.Range(0, 6).Where(i => CameraSide().Dot(_gizmo.DirectionOfEnd(i)) > -0.5f).ToList();
            bool found = inSight.Count == 5 && inSight.All(i => _gizmo.EndAt(_gizmo.PositionOfEnd(i)) == i) && _gizmo.EndAt(_gizmo.BallCentre + new Vector2(30f, 30f)) < 0;
            int side = inSight.First(i => Mathf.Abs(CameraSide().Dot(_gizmo.DirectionOfEnd(i))) < 0.5f);
            _gizmo.Press(_gizmo.PositionOfEnd(side));
            _gizmo.Release(_gizmo.PositionOfEnd(side));
            await ViewSettled();
            bool looked = CameraSide().Dot(_gizmo.DirectionOfEnd(side)) > 0.999f;
            // Dragged from an end, it turns the scan and looks at no side.
            _rig.ResetView(snap: true);
            await ViewSettled();
            _gizmo.SetCamera(_rig.ViewBasis);
            Vector3 before = CameraSide();
            Vector2 from = _gizmo.PositionOfEnd(side);
            _gizmo.Press(from);
            _gizmo.Move(from + new Vector2(0f, 12f));
            _gizmo.Move(from + new Vector2(0f, 30f));
            _gizmo.Release(from + new Vector2(0f, 30f));
            await ViewSettled();
            bool dragged = CameraSide().DistanceTo(before) > 0.05f && Enumerable.Range(0, 6).All(i => CameraSide().Dot(_gizmo.DirectionOfEnd(i)) < 0.999f);
            return found && looked && dragged;
        }

        // ---- The ring, the same in each look: it lights under the pointer and while held; dragged it rolls the scan; clicked it flips the scan over from that side.
        async Task<bool> RingWorks()
        {
            _rig.ResetView(snap: true);
            await ViewSettled();
            _gizmo.SetCamera(_rig.ViewBasis);
            Basis upright = _rig.ViewBasis;
            _gizmo.Hover(_gizmo.OnRing(-1.2f));
            bool lights = _gizmo.RingIsLit;
            _gizmo.Hover(_gizmo.BallCentre + new Vector2(34f, 34f));
            lights = lights && !_gizmo.RingIsLit;
            _gizmo.Press(_gizmo.OnRing(0f));
            _gizmo.Move(_gizmo.OnRing(0.15f));
            _gizmo.Move(_gizmo.OnRing(0.3f));
            lights = lights && _gizmo.RingIsLit;
            _gizmo.Release(_gizmo.OnRing(0.3f));
            await ViewSettled();
            bool rolls = upright.Z.Dot(_rig.ViewBasis.Z) > 0.999f && upright.X.AngleTo(_rig.ViewBasis.X) is > 0.27f and < 0.33f;
            _rig.ResetView(snap: true);
            await ViewSettled();
            // A click may wander a pixel or two.
            _gizmo.Press(_gizmo.OnRing(0f));
            _gizmo.Move(_gizmo.OnRing(0f) + new Vector2(1f, 2f));
            _gizmo.Release(_gizmo.OnRing(0f) + new Vector2(1f, 2f));
            await ViewSettled();
            bool sideways = upright.Z.Dot(_rig.ViewBasis.Z) < -0.999f && upright.Y.Dot(_rig.ViewBasis.Y) > 0.999f;
            _rig.ResetView(snap: true);
            await ViewSettled();
            _gizmo.Press(_gizmo.OnRing(-Mathf.Pi * 0.5f));
            _gizmo.Release(_gizmo.OnRing(-Mathf.Pi * 0.5f));
            await ViewSettled();
            bool over = upright.Z.Dot(_rig.ViewBasis.Z) < -0.999f && upright.Y.Dot(_rig.ViewBasis.Y) < -0.999f;
            _rig.ResetView(snap: true);
            await ViewSettled();
            _gizmo.SetCamera(_rig.ViewBasis);
            _gizmo.Hover(_gizmo.BallCentre + new Vector2(34f, 34f));
            return lights && rolls && sideways && over;
        }

        // A. The globe.
        SetBallLook(BallLook.Globe);
        await Frames(2);
        bool globeEnds = await EndsWork();
        bool globeRing = await RingWorks();
        // The ends are in their lines' colours whether or not the scan's views are set up (agreed 2026-12-04).
        bool coloured = Enumerable.Range(0, 6).All(i => _gizmo.ColourOfEnd(i) == ViewGizmo.AxisColours[i / 2]) && _gizmo.EndsAreNamed == (OrientationOnShow() != null);
        Check("looks, the globe: its six ends are caps in their lines' colours, set up or not, found under the pointer (the one behind the ball is not in the way); one pressed looks straight at that side, and dragged from it the ball turns the scan; its ring lights under the pointer and while held, dragged it rolls the scan, and clicked it flips the scan over from that side (at its right sideways, at its top over)",
            globeEnds && globeRing && coloured && _gizmo.Size.X >= ViewGizmo.Extent - 0.5f);
        _gizmo.Hover(_gizmo.OnRing(-1.2f));
        await Snapshot("looks-1-globe");
        _rig.OrbitBy(new Vector2(70f, -45f));
        await ViewSettled();
        _gizmo.Hover(_gizmo.BallCentre + new Vector2(34f, 34f));
        await Snapshot("looks-2-globe-turned");

        // B. Clean rings.
        SetBallLook(BallLook.CleanRings);
        await Frames(2);
        bool ringsEnds = await EndsWork();
        bool ringsRing = await RingWorks();
        Check("looks, clean rings: its six ends are labelled pills found under the pointer; one pressed looks straight at that side, and dragged from it the ball turns the scan; its thin ring lights, rolls and flips as the globe's does",
            ringsEnds && ringsRing);
        _gizmo.Hover(_gizmo.OnRing(-1.2f));
        await Snapshot("looks-3-clean-rings");
        _rig.OrbitBy(new Vector2(70f, -45f));
        await ViewSettled();
        _gizmo.Hover(_gizmo.BallCentre + new Vector2(34f, 34f));
        await Snapshot("looks-4-clean-rings-turned");

        // C. The view cube: a face, an edge and a corner each look from there.
        SetBallLook(BallLook.ViewCube);
        _rig.ResetView(snap: true);
        await ViewSettled();
        _gizmo.SetCamera(_rig.ViewBasis);
        int facing = Enumerable.Range(0, 6).MaxBy(i => CameraSide().Dot(_gizmo.DirectionOfEnd(i)));
        // Two ends across the view from the one facing: the top, or the front where the top faces; and a side, or the front where a side faces.
        int first = facing / 2 == 1 ? 0 : 2, second = facing / 2 == 2 ? 0 : 4;
        Vector3 front = _gizmo.DirectionOfEnd(facing), top = _gizmo.DirectionOfEnd(first), beside = _gizmo.DirectionOfEnd(second);
        // Where on the control a place of the cube is: the middle of the spots that answer to it.
        Vector2? SpotOf(Vector3 part)
        {
            List<Vector2> spots = new();
            for (float y = -44f; y <= 44f; y += 2f)
                for (float x = -44f; x <= 44f; x += 2f)
                    if (_gizmo.CubePartAt(_gizmo.BallCentre + new Vector2(x, y)) is { } found && found.DistanceTo(part) < 0.01f) spots.Add(_gizmo.BallCentre + new Vector2(x, y));
            return spots.Count == 0 ? null : spots.Aggregate(Vector2.Zero, (sum, spot) => sum + spot) / spots.Count;
        }
        bool faceFound = _gizmo.EndAt(_gizmo.BallCentre) == facing && _gizmo.PositionOfEnd(facing).DistanceTo(_gizmo.BallCentre) < 0.5f
            && _gizmo.CubePartAt(_gizmo.BallCentre + new Vector2(60f, 0f)) == null;
        Vector2? edgeAt = SpotOf(front + top), cornerAt = SpotOf(front + top + beside);
        string faceTip = _gizmo._GetTooltip(_gizmo.BallCentre), edgeTip = edgeAt is { } e0 ? _gizmo._GetTooltip(e0) : "", cornerTip = cornerAt is { } c0 ? _gizmo._GetTooltip(c0) : "";
        bool said = faceTip.StartsWith("Click to look at the ") && edgeTip.StartsWith("Click to look from between the ") && edgeTip.Contains(" and ")
            && cornerTip.StartsWith("Click to look from between the ") && cornerTip.Contains(", ") && _gizmo._GetTooltip(_gizmo.OnRing(1f)) == _gizmo.TooltipText;
        bool edgeLooked = false, cornerLooked = false;
        if (edgeAt is { } edge)
        {
            _gizmo.Hover(edge);
            await Snapshot("looks-5-view-cube-edge-lit");
            _gizmo.Press(edge);
            _gizmo.Release(edge);
            await ViewSettled();
            edgeLooked = CameraSide().Dot((front + top).Normalized()) > 0.999f && _rig.ViewBasis.Y.Dot(_gizmo.DirectionOfEnd(2)) > 0.5f;
            _gizmo.SetCamera(_rig.ViewBasis);
            await Snapshot("looks-6-view-cube-from-an-edge");
        }
        _rig.ResetView(snap: true);
        await ViewSettled();
        _gizmo.SetCamera(_rig.ViewBasis);
        bool faceLooked = false;
        if (cornerAt is { } corner)
        {
            _gizmo.Press(corner);
            _gizmo.Release(corner);
            await ViewSettled();
            cornerLooked = CameraSide().Dot((front + top + beside).Normalized()) > 0.999f && _rig.ViewBasis.Y.Dot(_gizmo.DirectionOfEnd(2)) > 0.5f;
            _gizmo.SetCamera(_rig.ViewBasis);
            // From a corner three faces are in sight: the middle of one pressed looks straight at that side.
            Vector2 topAt = _gizmo.PositionOfEnd(first);
            _gizmo.Hover(topAt);
            await Snapshot("looks-7-view-cube-from-a-corner");
            bool three = new[] { facing, first, second }.All(i => _gizmo.EndAt(_gizmo.PositionOfEnd(i)) == i);
            _gizmo.Press(topAt);
            _gizmo.Release(topAt);
            await ViewSettled();
            faceLooked = three && CameraSide().Dot(top) > 0.999f;
        }
        // Dragged, the cube turns the scan and looks at no side.
        _rig.ResetView(snap: true);
        await ViewSettled();
        _gizmo.SetCamera(_rig.ViewBasis);
        Vector3 sideBefore = CameraSide();
        _gizmo.Press(_gizmo.BallCentre);
        _gizmo.Move(_gizmo.BallCentre + new Vector2(14f, 0f));
        _gizmo.Move(_gizmo.BallCentre + new Vector2(30f, 0f));
        _gizmo.Release(_gizmo.BallCentre + new Vector2(30f, 0f));
        await ViewSettled();
        bool cubeDragged = CameraSide().DistanceTo(sideBefore) > 0.1f && Mathf.Abs(_rig.Camera.GlobalPosition.DistanceTo(_rig.Pivot) - _rig.Distance) < 0.001f;
        bool cubeRing = await RingWorks();
        Check("looks, the view cube: the scan's named sides as a cube that turns with the scan; the face under the pointer is found, and its edges and corners; a click on a face looks straight at that side, on an edge from between its two sides, on a corner from between its three, the top kept up; the tooltip says which; dragged, the cube turns the scan; its ring lights, rolls and flips as the globe's does",
            faceFound && edgeAt != null && cornerAt != null && said && edgeLooked && cornerLooked && faceLooked && cubeDragged && cubeRing);
        _rig.ResetView(snap: true);
        await ViewSettled();

        // ---- The light, the globe's and the view cube's look: a lit ball with the sun on it, and a slim slider for how bright.
        SetBallLook(BallLook.Globe);
        SetLight(DefaultLight);
        SetLightLevel(1f);
        await Frames(2);
        bool scale = Mathf.Abs(_lightBall.LevelAt(0f)) < 1e-5f && Mathf.Abs(_lightBall.LevelAt(0.65f) - 1f) < 1e-4f && Mathf.Abs(_lightBall.LevelAt(1f) - LightLevelMost) < 1e-4f
            && Mathf.Abs(_lightBall.AlongOf(1f) - 0.65f) < 1e-5f && Mathf.Abs(_lightBall.AlongOf(2f) - 0.825f) < 1e-4f && _lightBall.SliderSpot(1f).Y > _lightBall.BallCentre.Y + _lightBall.BallRadius;
        LightPress(_lightBall.SliderSpot(0.5f));
        bool half = Mathf.Abs(_lightLevel - 0.5f) < 1e-4f && Mathf.Abs(_keyLight.LightEnergy - KeyLightEnergy * 0.5f) < 1e-4f && _lightCaption.Text == "50%" && _lightBall.LevelWords == "50 %"
            && _lightDirection.DistanceTo(DefaultLight) < 1e-4f;
        LightDrag(_lightBall.SliderSpot(2f) + new Vector2(0f, 30f));
        bool twice = Mathf.Abs(_lightLevel - 2f) < 1e-4f;
        LightDrag(_lightBall.SliderSpot(LightLevelMost) + new Vector2(60f, 0f));
        bool most = Mathf.Abs(_lightLevel - LightLevelMost) < 1e-4f;
        LightDrag(_lightBall.SliderSpot(0f) - new Vector2(60f, 0f));
        bool off = _lightLevel == 0f && _keyLight.LightEnergy == 0f;
        LightRelease(_lightBall.SliderSpot(0f));
        // The ball still moves the light, and leaves how bright it is alone; a double-click puts both back.
        SetLightLevel(1.5f);
        Vector3 fromLeft = LightBall.DirectionAt(new Vector2(-0.6f, 0.3f));
        Vector2 leftSpot = _lightBall.BallCentre + new Vector2(-0.6f, 0.3f) * _lightBall.BallRadius;
        LightPress(leftSpot);
        LightRelease(leftSpot);
        await Frames(2);
        bool moved = LightInView().DistanceTo(fromLeft) < 1e-3f && Mathf.Abs(_lightLevel - 1.5f) < 1e-4f;
        await Snapshot("looks-8-light-globe");
        LightPress(_lightBall.BallCentre, twice: true);
        bool putBack = _lightDirection.DistanceTo(DefaultLight) < 1e-4f && Mathf.Abs(_lightLevel - 1f) < 1e-4f;
        bool noButtons = !_lightRow.IsVisibleInTree() && !_lightDimmer.IsVisibleInTree() && !_lightCaption.IsVisibleInTree() && _lightBall.Size.Y > _lightBall.Size.X + 20f;
        SetBallLook(BallLook.ViewCube);
        await Frames(2);
        bool cubeAlike = !_lightRow.IsVisibleInTree() && _lightBall.Size.Y > _lightBall.Size.X + 20f;
        Check("looks, the light (the globe's and the view cube's look): under the lit ball a slim slider sets how bright the light is, the light as it starts about two thirds along as page P1 draws it, from off to the brightest, in place of − and +; the ball still moves the light, leaving how bright it is alone; a double-click puts both back",
            scale && half && twice && most && off && moved && putBack && noButtons && cubeAlike);

        // ---- The light, the clean rings' look: a ring for where it comes from, an arc for how high, the same in words; − and + kept.
        SetBallLook(BallLook.CleanRings);
        SetLight(DefaultLight);
        SetLightLevel(1f);
        await Frames(2);
        float heightBefore = _lightBall.Height;
        int degrees = Mathf.RoundToInt(Mathf.RadToDeg(heightBefore));
        bool wordsAsStarted = _lightBall.Words == $"upper right · {degrees}° up · 100 %" && degrees is > 30 and < 60;
        await Snapshot("looks-9-light-clean-rings");
        Vector2 upperLeft = _lightBall.HeadingSpot(Mathf.Pi * 0.75f);
        LightPress(upperLeft);
        LightRelease(upperLeft);
        await Frames(2);
        bool round = Mathf.Abs(_lightBall.Height - heightBefore) < 1e-3f && _lightDirection.X < -0.3f && Mathf.Abs(_lightDirection.X + _lightDirection.Y) < 1e-3f
            && LightInView().DistanceTo(_lightDirection) < 1e-3f && _lightBall.Words == $"upper left · {degrees}° up · 100 %";
        // The arc's middle, from its foot and its top.
        Vector2 arcMiddle = new(_lightBall.HeightSpot(Mathf.Pi * 0.5f).X, _lightBall.HeightSpot(0f).Y);
        LightPress(_lightBall.HeightSpot(Mathf.DegToRad(20f)));
        bool high = Mathf.Abs(Mathf.RadToDeg(_lightBall.Height) - 20f) < 0.1f && Mathf.Abs(_lightBall.Heading - Mathf.Pi * 0.75f) < 1e-3f && _lightBall.Words == "upper left · 20° up · 100 %";
        // Dragged below the arc's line, the light is behind the scan.
        LightDrag(arcMiddle + new Vector2(Mathf.Cos(Mathf.DegToRad(30f)), Mathf.Sin(Mathf.DegToRad(30f))) * _lightBall.BallRadius);
        await Frames(2);
        bool behind = _lightBall.IsBehind && Mathf.Abs(Mathf.RadToDeg(_lightBall.Height) + 30f) < 0.1f && Mathf.Abs(_lightBall.Heading - Mathf.Pi * 0.75f) < 1e-3f
            && _lightBall.Words == "upper left · 30° behind · 100 %" && LightInView().DistanceTo(_lightDirection) < 1e-3f && LightInView().Z < -0.4f;
        await Snapshot("looks-10-light-clean-rings-behind");
        // Dragged to the arc's top, the light comes from where the viewer stands; the ring still says where it was.
        LightDrag(arcMiddle + new Vector2(-4f, -_lightBall.BallRadius));
        bool straight = _lightDirection.DistanceTo(Vector3.Back) < 1e-3f && _lightBall.Words == "from where you look · 100 %" && Mathf.Abs(_lightBall.Heading - Mathf.Pi * 0.75f) < 1e-3f;
        LightRelease(arcMiddle);
        bool buttons = _lightRow.IsVisibleInTree() && _lightDimmer.IsVisibleInTree() && _lightBrighter.IsVisibleInTree() && !_lightCaption.IsVisibleInTree() && _lightBall.Size.X > _lightBall.Size.Y + 20f;
        _lightBrighter.EmitSignal(BaseButton.SignalName.Pressed);
        bool brighter = Mathf.Abs(_lightLevel - 1.1f) < 1e-4f && _lightBall.Words.EndsWith("· 110 %");
        _lightBall._GuiInput(new InputEventMouseButton { ButtonIndex = MouseButton.WheelDown, Pressed = true, Position = _lightBall.BallCentre });
        bool wheel = Mathf.Abs(_lightLevel - 1f) < 1e-4f;
        LightPress(_lightBall.BallCentre, twice: true);
        bool dialBack = _lightDirection.DistanceTo(DefaultLight) < 1e-4f && _lightBall.Words == $"upper right · {degrees}° up · 100 %";
        Check("looks, the light (the clean rings' look): a ring for where the light comes from round the scan as you see it, an arc for how high it stands off the view, and the same in words; dragged round the ring the light keeps how high it stands, dragged on the arc it keeps where it is, below the arc's line it is behind the scan and says so, at its top it comes from where you look; − and + stay under it, the wheel steps too, a double-click puts it back",
            wordsAsStarted && round && high && behind && straight && buttons && brighter && wheel && dialBack);

        // ---- With the ends named, as a scan that is set up has them: each look draws the names in the ends' colours, and the view cube's tooltip says them.
        string[] endNames = { "Anterior", "Posterior", "Superior", "Inferior", "Right", "Left" };
        SetBallLook(BallLook.ViewCube);
        SetLight(DefaultLight);
        SetLightLevel(1f);
        _rig.ResetView(snap: true);
        await ViewSettled();
        _gizmo.SetEnds(Enumerable.Range(0, 6).Select(_gizmo.DirectionOfEnd).ToArray(), endNames, named: true);
        _gizmo.SetCamera(_rig.ViewBasis);
        string nearName = endNames[Enumerable.Range(0, 6).MaxBy(i => CameraSide().Dot(_gizmo.DirectionOfEnd(i)))].ToLowerInvariant();
        bool namedFace = _gizmo._GetTooltip(_gizmo.BallCentre) == $"Click to look at the {nearName} side. Drag the cube to turn the model";
        string namedEdge = SpotOf(front + top) is { } namedAt ? _gizmo._GetTooltip(namedAt) : "";
        bool namedSides = namedFace && namedEdge.StartsWith("Click to look from between the ") && namedEdge.Contains(nearName) && namedEdge.EndsWith(" sides. Drag the cube to turn the model")
            && endNames.Count(name => namedEdge.Contains(name.ToLowerInvariant())) == 2;
        _rig.OrbitBy(new Vector2(60f, -40f));
        await ViewSettled();
        _gizmo.SetCamera(_rig.ViewBasis);
        _gizmo.Hover(_gizmo.OnRing(2.4f));
        await Snapshot("looks-11-named-view-cube");
        SetBallLook(BallLook.Globe);
        await Snapshot("looks-12-named-globe");
        SetBallLook(BallLook.CleanRings);
        await Snapshot("looks-13-named-clean-rings");
        // The ends again as the scan on show has them.
        RefreshViews(goHome: false);
        _rig.ResetView(snap: true);
        await ViewSettled();

        // ---- Each look says what it does: the ball's and the light's tooltips.
        List<string> noTip = new();
        foreach (BallLook look in System.Enum.GetValues<BallLook>())
        {
            SetBallLook(look);
            if (string.IsNullOrWhiteSpace(_gizmo.TooltipText) || _gizmo.TooltipText.Contains("cube") != (look == BallLook.ViewCube) || !_gizmo.TooltipText.Contains("click the ring")) noTip.Add($"{look}: the ball");
            if (string.IsNullOrWhiteSpace(_lightBall.TooltipText) || _lightBall.TooltipText.Contains("slider") == (look == BallLook.CleanRings)) noTip.Add($"{look}: the light");
        }
        foreach (string missing in noTip) GD.Print("  its tooltip does not say what it does: " + missing);
        Check("looks: in each look the ball's tooltip and the light's say what they do there (the ring's click, the cube's faces, edges and corners, the slider or the dial); with the ends named, the view cube's tooltip names the side, or the two sides, a click looks from",
            noTip.Count == 0 && namedSides);
    }
}
