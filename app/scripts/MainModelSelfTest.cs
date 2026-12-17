// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Bones.Core.Import;
using Bones.Data;
using Bones.Import;
using Bones.Model;
using Bones.Ui;
using Bones.View;
using Godot;
using Side = Bones.Core.Side;

namespace Bones;

/// <summary>
/// Self-test for the model features: the gyro ball, named views, the model
/// configuration page and annotations. Everything is written to a temporary
/// copy of the pack; the real pack and the person's own notes are never touched.
/// </summary>
public partial class Main
{
    /// <summary>Press the unit that is not on, in the Display part's Units row (B3).</summary>
    private void PressOtherUnit() => _unitsChoice.ButtonAt(Measure.Unit == LengthUnit.Inches ? 0 : 1).EmitSignal(BaseButton.SignalName.Pressed);

    /// <summary>On now's rows, each the button with its words.</summary>
    private List<Button> OnNowButtons() => _onNowList.GetChildren().OfType<HBoxContainer>().Select(row => row.GetChild<Button>(0)).ToList();

    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    /// <summary>Wait until the view has stopped gliding, however fast or slow the frames come.</summary>
    private async Task ViewSettled()
    {
        await Frames(2);
        for (int i = 0; i < 2000 && _rig.IsMoving; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await Frames(2);
    }

    /// <summary>Wait until a section asked for has been laid and its outline worked out.</summary>
    private async Task SectionLaid()
    {
        for (int i = 0; i < 60 * 120 && (_section == null || _cutter == null || _outlineDue || _outline == null); i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await Frames(2);
    }

    /// <summary>How many parts under a node are aids the app drew with a scan, which are no part of the scan.</summary>
    private static int DrawnAidsUnder(Node under) => (under.HasMeta(DrawnAidMark) ? 1 : 0) + under.GetChildren().Sum(DrawnAidsUnder);

    private async Task WaitForSurface()
    {
        for (int i = 0; i < 60 * 120 && _surfaceTask != null; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await Frames(2);
    }

    /// <summary>Which side of the pivot the camera is on, as a unit vector.</summary>
    private Vector3 CameraSide() => (_rig.Camera.GlobalPosition - _rig.Pivot).Normalized();

    private async Task RunModelSelfTest(System.Action<string, bool> Check)
    {
        if (_pack == null)
        {
            Check("model features: a pack is loaded", false);
            return;
        }

        ContentPack realPack = _pack;
        string realRecords = File.ReadAllText(Path.Combine(_packDirectory, "specimens.json"));
        string[] realSettingsBefore = Directory.GetFiles(_packDirectory, ModelSettingsStore.FileName, SearchOption.AllDirectories);
        string project = Path.Combine(Path.GetTempPath(), "bones-selftest-model-" + System.Guid.NewGuid().ToString("N"));
        try
        {
            // ---- A temporary pack with two made-up scans: a ball on the midline and a box filed as a left femur.
            string packCopy = ImportFixtures.CopyPackRecords(realPack, project);
            string ballFile = ImportFixtures.WriteDenseBall(Path.Combine(project, "downloads", "Self_Test", "ball"), 180, 30f, out _);
            string boxFile = ImportFixtures.WriteTexturedBox(Path.Combine(project, "downloads", "Self_Test", "box"), 64, 32);
            ImportRequest Request(string file, string bone) => new()
            {
                ScanFile = file, BoneId = bone, Source = "Self Test", Licence = "CC0", Attribution = "Self Test", Method = "CT", Units = "mm",
                RealBoneConfirmed = true, LicenceConfirmed = true,
            };
            ImportOutcome ball = await Task.Run(() => ImportPipeline.Run(Request(ballFile, "sternum"), packCopy, new EngineImportServices()));
            ImportOutcome box = await Task.Run(() => ImportPipeline.Run(Request(boxFile, "femur_l"), packCopy, new EngineImportServices()));
            Check("model features: the two test shapes are in the temporary pack", ball.Ok && box.Ok);
            if (!ball.Ok || !box.Ok) return;
            string ballSettings = Path.Combine(packCopy, "specimens", ball.SpecimenId, ModelSettingsStore.FileName);
            string boxSettings = Path.Combine(packCopy, "specimens", box.SpecimenId, ModelSettingsStore.FileName);

            _authoringOverride = true;
            _notesFolderOverride = Path.Combine(project, "notes");
            LoadPack(packCopy);
            SelectInList(ball.SpecimenId);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            await Frames(3);

            // ---- Before set-up: no named views.
            Check("views: a model that has not been set up has no named views yet", _viewButtons.All(b => b.Disabled) && OrientationOnShow() == null);
            await Snapshot("model-1-not-set-up");

            // ---- The gyro ball.
            Check("gyro ball: it is laid out and shows six ends", _gizmo.Size.X >= 180f && Enumerable.Range(0, 6).Select(_gizmo.PositionOfEnd).Distinct().Count() >= 5);
            Vector3 before = CameraSide();
            _gizmo.Press(_gizmo.BallCentre + new Vector2(20f, 20f));
            _gizmo.Move(_gizmo.BallCentre + new Vector2(50f, 20f));
            _gizmo.Release(_gizmo.BallCentre + new Vector2(50f, 20f));
            await Frames(3);
            Check("gyro ball: dragging the ball turns the view, keeping the distance",
                CameraSide().DistanceTo(before) > 0.1f && Mathf.Abs(_rig.Camera.GlobalPosition.DistanceTo(_rig.Pivot) - _rig.Distance) < 0.001f);

            _rig.ResetView(snap: true);
            await Frames(2);
            // End number 4 is the model's +x; pressing it looks along x.
            _gizmo.SetCamera(_rig.ViewBasis);
            Vector2 xEnd = _gizmo.PositionOfEnd(4);
            Check("gyro ball: an end can be found under the pointer", _gizmo.EndAt(xEnd) == 4);
            _gizmo.Press(xEnd);
            _gizmo.Release(xEnd);
            await ViewSettled();
            Check("gyro ball: pressing an end looks straight at that side", CameraSide().Dot(Vector3.Right) > 0.999f);

            _rig.ResetView(snap: true);
            await Frames(2);
            _gizmo.SetCamera(_rig.ViewBasis);
            Vector3 marker = _rig.Pivot + new Vector3(20f, 0f, 0f);
            float AngleOnScreen() => (_rig.Camera.UnprojectPosition(marker) - _rig.Camera.UnprojectPosition(_rig.Pivot)).Angle();
            float angleBefore = AngleOnScreen();
            _gizmo.Press(_gizmo.OnRing(0f));
            _gizmo.Move(_gizmo.OnRing(0.25f));
            _gizmo.Move(_gizmo.OnRing(0.5f));
            _gizmo.Release(_gizmo.OnRing(0.5f));
            await Frames(3);
            float turned = Mathf.Wrap(AngleOnScreen() - angleBefore, -Mathf.Pi, Mathf.Pi);
            Check($"gyro ball: dragging the ring rolls the view the way the finger goes (finger 0.50, model {turned:0.00})",
                Mathf.Abs(turned - 0.5f) < 0.02f && CameraSide().Dot(Vector3.Back) > 0.999f);

            _rig.ResetView(snap: true);
            await Frames(2);
            _rig.TurnBy(Mathf.Pi * 0.5f, 0f, 0f);
            await ViewSettled();
            Check("turn buttons: a quarter turn is a quarter turn", Mathf.Abs(CameraSide().Dot(Vector3.Back)) < 0.01f && Mathf.Abs(CameraSide().Y) < 0.01f);

            // ---- The model configuration page: set the orientation from a view.
            _rig.ResetView(snap: true);
            await Frames(2);
            Check("set up: the facing side and the top cannot be the same axis", !_modelPanel.SetFromView(BodyDirection.Anterior, BodyDirection.Posterior));
            Check("set up: the orientation is set from the view on screen", _modelPanel.SetFromView(BodyDirection.Anterior, BodyDirection.Superior));
            ModelOrientation? set = OrientationOnShow();
            Check("set up: facing the anterior side with superior up, anterior is toward the viewer and the body's right on the viewer's left",
                set != null && V(set.Anterior).IsEqualApprox(Vector3.Back) && V(set.Superior).IsEqualApprox(Vector3.Up) && V(set.Right).IsEqualApprox(Vector3.Left));
            Check("set up: the settings are saved beside the scan, in the pack", File.Exists(ballSettings) && File.ReadAllText(ballSettings).Contains("\"orientation\""));
            Check("views: once set up, the six view buttons carry the model's names",
                _viewButtons.All(b => !b.Disabled) && _viewButtons.Select(b => b.Text).SequenceEqual(new[] { "Anterior", "Posterior", "Superior", "Inferior", "Right", "Left" }));

            LookAtEnd(1);
            await ViewSettled();
            Check("views: the posterior view stands behind the model with superior at the top",
                CameraSide().Dot(Vector3.Forward) > 0.999f && _rig.ViewBasis.Y.Dot(Vector3.Up) > 0.999f);
            LookAtEnd(2);
            await ViewSettled();
            Check("views: the superior view looks down with anterior at the top",
                CameraSide().Dot(Vector3.Up) > 0.999f && _rig.ViewBasis.Y.Dot(Vector3.Back) > 0.999f);
            LookAtEnd(4);
            await ViewSettled();
            Check("views: the right view stands on the body's right", CameraSide().Dot(Vector3.Left) > 0.999f);
            _viewButtons[5].EmitSignal(BaseButton.SignalName.Pressed);
            await ViewSettled();
            Check("views: pressing a view button does the same", CameraSide().Dot(Vector3.Right) > 0.999f);
            _rig.ResetView();
            await ViewSettled();
            Check("views: Reset returns to the anterior view", CameraSide().Dot(Vector3.Back) > 0.999f);

            _modelPanel.ChooseTerms("limb");
            Check("set up: choosing another family of terms renames the views and is saved",
                _viewButtons[2].Text == "Proximal" && _viewButtons[3].Text == "Distal" && File.ReadAllText(ballSettings).Contains("\"superior\": \"Proximal\""));
            _modelPanel.ChooseTerms("general");
            _modelPanel.ShowTab(1);
            await Snapshot("model-2-set-up-page");
            _modelPanel.ShowTab(0);

            // ---- Annotations: a point, a line and an area, picked on the model.
            _rig.ResetView(snap: true);
            await Frames(3);
            Vector2 Screen(float degreesRight, float degreesUp)
            {
                float a = Mathf.DegToRad(degreesRight), b = Mathf.DegToRad(degreesUp);
                return _rig.Camera.UnprojectPosition(new Vector3(Mathf.Sin(a) * Mathf.Cos(b), Mathf.Sin(b), Mathf.Cos(a) * Mathf.Cos(b)) * 30f);
            }
            ModelSettings Saved() => ModelSettingsStore.Load(ballSettings, out _);

            Check("annotations: nothing is being added until asked", !_modelPanel.IsPicking);
            _modelPanel.StartPicking(AnnotationKind.Point);
            OnTap(new Vector2(3f, 3f));
            Check("annotations: a tap that misses the model places nothing", _modelPanel.IsPicking && !_modelPanel.AllAnnotations().Any());
            OnTap(Screen(0f, 0f));
            Annotation? point = _modelPanel.AllAnnotations().FirstOrDefault();
            Check("annotations: a point is placed where the model was tapped, with the surface direction there",
                point is { Kind: AnnotationKind.Point } && V(point.Start).DistanceTo(new Vector3(0f, 0f, 30f)) < 0.3f && V(point.Normal).Dot(Vector3.Back) > 0.98f
                && !_modelPanel.IsPicking && _modelPanel.SelectedId == point.Id);
            _modelPanel.Rename("Test tubercle");
            _modelPanel.Annotate("A note about it");
            _modelPanel.Recolour("#ff5a5f");
            Check("annotations: name, note and colour are saved into the pack",
                Saved().Annotations is [{ Name: "Test tubercle", Note: "A note about it", Colour: "#ff5a5f", Study: true }]);

            _modelPanel.StartPicking(AnnotationKind.Line);
            OnTap(Screen(-25f, 10f));
            Check("annotations: a line waits for its second spot", _modelPanel.IsPicking && _modelPanel.AllAnnotations().Count() == 1);
            OnTap(Screen(-25f, -20f));
            ulong surfaceStart = Time.GetTicksMsec();
            await WaitForSurface();
            Annotation? line = _modelPanel.AllAnnotations().FirstOrDefault(a => a.Kind == AnnotationKind.Line);
            float arc = 30f * Mathf.DegToRad(30f);
            double lineLength = line == null ? 0 : Enumerable.Range(1, line.Path.Count - 1).Sum(i => V(line.Path[i]).DistanceTo(V(line.Path[i - 1])));
            Check($"annotations: a line follows the surface from start to stop ({line?.Path.Count ?? 0} points, {lineLength:0.0} mm for an arc of {arc:0.0} mm)",
                line != null && line.Path.Count > 5 && line.Path.All(p => Mathf.Abs(V(p).Length() - 30f) < 0.01f) && lineLength >= arc * 0.98 && lineLength < arc * 1.3);
            _modelPanel.Rename("Test ridge");

            _modelPanel.StartPicking(AnnotationKind.Area);
            OnTap(Screen(25f, 0f));
            OnTap(Screen(25f, 12f));
            await WaitForSurface();
            Annotation? area = _modelPanel.AllAnnotations().FirstOrDefault(a => a.Kind == AnnotationKind.Area);
            float reach = 30f * Mathf.DegToRad(12f);
            List<int> patch = area != null && _surface != null
                ? _surface.Patch(_surface.NearestPoint(area.Start[0], area.Start[1], area.Start[2]), area.Radius) : new List<int>();
            Check($"annotations: an area reaches from its centre to the picked edge along the surface (reach {area?.Radius ?? 0:0.0} mm for an arc of {reach:0.0} mm, {patch.Count} triangles)",
                area != null && area.Radius >= reach * 0.98 && area.Radius < reach * 1.3 && patch.Count > 20
                && patch.All(t => { (int a, int b, int c) = _surface!.CornersOf(t); return new[] { a, b, c }.All(p => V(_surface.PositionOf(p)).DistanceTo(V(area.Start)) <= area.Radius + 0.01f); }));
            _modelPanel.Rename("Test fossa");
            _modelPanel.Recolour("#2ec4f1");

            Check("annotations: each new one starts in a different colour", new[] { point!.Colour, line!.Colour, area!.Colour }.Distinct().Count() == 3);
            Check("annotations: all three kinds are saved and read back", Saved().Annotations.Select(a => a.Kind).SequenceEqual(new[] { AnnotationKind.Point, AnnotationKind.Line, AnnotationKind.Area })
                && Saved().Annotations[1].Path.Count == line.Path.Count && Saved().Annotations[2].Radius > 0);
            await Frames(3);
            int drawn = _annotationLayer.GetChildren().Sum(group => group.GetChildCount());
            Check($"annotations: they are drawn on the model with their names ({drawn} marks)",
                drawn >= 6 && _labels.Entries.Where(e => !e.Minor).Select(e => e.Text).OrderBy(t => t).SequenceEqual(new[] { "Test fossa", "Test ridge", "Test tubercle" }));
            Check("names: a line has its name, shown while any part of the line faces the viewer",
                _labels.Entries.FirstOrDefault(e => e.Id == line.Id) is { OnScreen: true, Text: "Test ridge" });
            await Snapshot("model-3-annotations");
            _rig.OrbitBy(new Vector2(-140f, 60f));
            _rig.ZoomBy(0.6f);
            await ViewSettled();
            await Snapshot("model-4-annotations-closer");

            _modelPanel.Select(point.Id);
            _modelPanel.SetShown(false);
            await Frames(2);
            Check("annotations: a hidden one is not drawn, and stays in the list", _labels.Entries.Count(e => !e.Minor) == 2 && _annotationLayer.GetChildCount() == 2 && Saved().Annotations.Count == 3);
            _modelPanel.SetShown(true);
            _modelPanel.Select(line.Id);
            _modelPanel.DeleteSelected();
            Check("annotations: one can be deleted", Saved().Annotations.Select(a => a.Name).SequenceEqual(new[] { "Test tubercle", "Test fossa" }) && _modelPanel.SelectedId == "");

            // ---- Names: callout labels that can be moved, and stay with the model as it turns.
            _rig.ResetView(snap: true);
            await ViewSettled();
            await Frames(2);
            FeatureLabels.Entry? name = _labels.Entries.FirstOrDefault(e => e.Id == point.Id && !e.Minor);
            Check("names: a feature's name hovers off the surface, joined to the feature by a line",
                name is { OnScreen: true } && name.At.DistanceTo(name.Anchor) > _subjectRadius * 0.1f && !name.Box.HasPoint(name.AnchorOnScreen) && name.Tip.Contains("A note about it"));
            Vector2 hold = name!.Box.GetCenter(), drop = hold + new Vector2(110f, -70f);
            Check("names: a name can be taken hold of, and only the names take the pointer", _labels._HasPoint(hold) && !_labels._HasPoint(hold + new Vector2(0f, 200f)) && _labels.Press(hold));
            _labels.Drag(drop);
            _labels.Release(drop);
            await Frames(2);
            Annotation movedPoint = _modelPanel.AllAnnotations().First(a => a.Id == point.Id);
            FeatureLabels.Entry? afterMove = _labels.Entries.FirstOrDefault(e => e.Id == point.Id && !e.Minor);
            Check("names: dragging a name moves it, and its new place is saved with the feature",
                movedPoint.Label.Length == 3 && afterMove != null && afterMove.Box.GetCenter().DistanceTo(drop) < 3f && Saved().Annotations[0].Label.Length == 3);
            await Snapshot("names-1-moved-off-the-model");
            Vector3 place = V(movedPoint.Label);
            _rig.OrbitBy(new Vector2(70f, 30f));
            await ViewSettled();
            await Frames(2);
            afterMove = _labels.Entries.FirstOrDefault(e => e.Id == point.Id && !e.Minor);
            Check("names: a moved name keeps its place on the model while the model turns",
                V(movedPoint.Label).DistanceTo(place) < 1e-4f && afterMove is { OnScreen: true }
                && afterMove.Box.GetCenter().DistanceTo(_rig.Camera.UnprojectPosition(place)) < 2f && afterMove.Box.GetCenter().DistanceTo(drop) > 20f);
            await Snapshot("names-2-turned-with-the-model");
            _labels.Press(afterMove!.Box.GetCenter());
            _labels.Release(afterMove.Box.GetCenter());
            Check("names: pressing a name without dragging chooses its feature", _modelPanel.SelectedId == point.Id);

            // ---- Showing and hiding one feature, and the right-click menu.
            string[] pointMenu = new[] { "Go to it", "Turn about it", ModelPanel.MenuRenameText, ModelPanel.MenuNotesText, "Put the name back beside it", ModelPanel.MenuPlaceAgainText, ModelPanel.MenuCopyText, ModelPanel.MenuTableText }
                .Concat(_modelPanel.Model!.Authoring ? new[] { ModelPanel.MenuStudyText } : System.Array.Empty<string>()).Concat(new[] { "Hide it", "Delete" }).ToArray();
            Check("menu: a feature's menu offers, as M12-chosen draws it: go to it, turn about it, rename, notes, put the name back, place it again, copy its figures, the table of measurements, hide it and delete",
                _modelPanel.MenuFor(point.Id).Select(m => m.Text).SequenceEqual(pointMenu)
                && _modelPanel.MenuFor(point.Id).All(m => m.Available));
            _modelPanel.MenuAction(point.Id, ModelPanel.MenuLabelHome);
            Check("menu: putting the name back clears its moved place", movedPoint.Label.Length == 0 && Saved().Annotations[0].Label.Length == 0
                && !_modelPanel.MenuFor(point.Id).First(m => m.Id == ModelPanel.MenuLabelHome).Available);
            _modelPanel.SetShownFor(area.Id, false);
            await Frames(2);
            Check("show and hide: one feature can be hidden from the list while another is chosen",
                _modelPanel.SelectedId == point.Id && !Saved().Annotations[1].Shown && _labels.Entries.All(e => e.Id != area.Id)
                && _modelPanel.MenuFor(area.Id).Any(m => m.Text == "Show it"));
            _modelPanel.MenuAction(area.Id, ModelPanel.MenuShowHide);
            Check("show and hide: the menu shows it again", Saved().Annotations[1].Shown);
            _rig.ResetView(snap: true);
            await ViewSettled();
            await Frames(2);
            OnRightTap(Screen(0f, 0f) + new Vector2(5f, 4f));
            await Frames(2);
            Check("menu: a right-click beside a feature on the model opens that feature's menu", _modelPanel.MenuIsOpen && _modelPanel.SelectedId == point.Id);
            await Snapshot("menu-1-right-click-on-model");
            _modelPanel.CloseMenu();
            OnRightTap(Screen(-40f, -40f));
            Check("menu: a right-click away from any feature opens nothing", !_modelPanel.MenuIsOpen);
            // It opened the model's menu, which is put away again: left open it lies over part of the view, and takes the next click made there.
            Check("menu: a right-click away from any feature opens the model's menu instead", _bar.OpenMenu == MenuModel);
            _bar.Close();
            _modelPanel.MenuAction(point.Id, ModelPanel.MenuEdit);
            Check("menu: edit chooses the feature, ready for its name to be typed", _modelPanel.SelectedId == point.Id);

            // ---- The brush: paint and unpaint.
            int countBeforeBrush = _modelPanel.AllAnnotations().Count();
            _modelPanel.StartPicking(AnnotationKind.Brush);
            _modelPanel.StopPainting();
            Check("brush: a painted area with nothing painted on it is dropped", _modelPanel.AllAnnotations().Count() == countBeforeBrush && !_modelPanel.IsPainting);
            _modelPanel.StartPicking(AnnotationKind.Brush);
            Check("brush: while the brush is in hand, a drag on the model paints instead of turning it", _modelPanel.IsPainting && _input.PaintMode && !_modelPanel.IsPicking);
            _modelPanel.SetBrushRadius(4.0);
            for (float degrees = -24f; degrees <= 24f; degrees += 4f) OnBrush(Screen(degrees, -16f), false);
            _modelPanel.StrokeEnded();
            Annotation brushed = _modelPanel.AllAnnotations().First(a => a.Kind == AnnotationKind.Brush);
            double PaintedArea() => _surface!.AreaOf(_surface.TrianglesAmong(Measure.FromRuns(Saved().Annotations.First(a => a.Kind == AnnotationKind.Brush).Painted, _surface.PointCount)));
            double strokeArea = PaintedArea();
            Check($"brush: a stroke 24 mm long with a 4 mm brush paints one joined band, saved with the model ({strokeArea:0} mm²)",
                strokeArea > 150 && strokeArea < 380 && brushed.PaintedOf == _surface!.PointCount && brushed.Painted.Count % 2 == 0);
            await Frames(2);
            await Snapshot("brush-1-painted");
            OnBrush(Screen(0f, -16f), true);
            _modelPanel.StrokeEnded();
            double trimmed = PaintedArea();
            Check($"brush: unpainting takes paint away where the brush passes ({trimmed:0} mm² left)", trimmed < strokeArea - 20 && trimmed > 40);
            _modelPanel.SetBrushErases(true);
            OnBrush(Screen(-24f, -16f), false);
            _modelPanel.SetBrushErases(false);
            _modelPanel.StopPainting();
            Check("brush: the Unpainting switch does the same, and putting the brush down gives drags back to turning",
                PaintedArea() < trimmed - 10 && !_modelPanel.IsPainting && !_input.PaintMode);
            await Frames(2);
            await Snapshot("brush-2-trimmed");
            _modelPanel.ResumePainting(brushed.Id);
            OnBrush(Screen(0f, -16f), false);
            _modelPanel.StopPainting();
            Check("brush: the brush can be picked up again on the same area, keeping what was there", PaintedArea() > trimmed - 10 && _modelPanel.DetailsOf(brushed).StartsWith("Surface painted:"));

            // ---- Measuring: distances point to point and overall, and the area of a polygon.
            _modelPanel.StartPicking(AnnotationKind.Distance);
            OnTap(Screen(-20f, 30f));
            Check("measure: one point is not yet a distance", !_modelPanel.FinishPicking() && _modelPanel.IsPickingMany && _modelPanel.Draft is { Path.Count: 1 });
            OnTap(Screen(0f, 30f));
            OnTap(Screen(20f, 30f));
            await Frames(2);
            await Snapshot("measure-1-distance-being-picked");
            Check("measure: three points finish as a distance", _modelPanel.FinishPicking() && !_modelPanel.IsPicking);
            Annotation distance = _modelPanel.AllAnnotations().First(a => a.Kind == AnnotationKind.Distance);
            double step = 30.0 * Mathf.Cos(Mathf.DegToRad(30f)) * 2.0 * Mathf.Sin(Mathf.DegToRad(10f));
            List<double> steps = Measure.Steps(distance.Path);
            Check($"measure: each step is the straight-line distance between its points ({steps[0]:0.00} and {steps[1]:0.00} mm; {step:0.00} expected), and the overall distance is their sum",
                steps.Count == 2 && steps.All(s => System.Math.Abs(s - step) < 0.4) && _modelPanel.DetailsOf(distance).Contains("Overall: " + Measure.Millimetres(steps.Sum()))
                && _modelPanel.DetailsOf(distance).Contains("Point 1 to 2: ") && !distance.Study);
            await Frames(2);
            Check("measure: the overall distance is on the feature's name, and each step has its own figure on the model",
                _labels.Entries.First(e => e.Id == distance.Id && !e.Minor).Text.EndsWith(Measure.Millimetres(steps.Sum()))
                && _labels.Entries.Where(e => e.Id == distance.Id && e.Minor).Select(e => e.Text).SequenceEqual(steps.Select(Measure.Millimetres)));

            _modelPanel.StartPicking(AnnotationKind.Polygon);
            foreach ((float right, float up) in new[] { (-16f, -4f), (16f, -4f), (16f, 20f) }) OnTap(Screen(right, up));
            _modelPanel.UndoPoint();
            Check("measure: a point can be taken back while picking", _modelPanel.PointsPicked == 2 && !_modelPanel.FinishPicking());
            OnTap(Screen(16f, 20f));
            OnTap(Screen(-16f, 20f));
            Check("measure: four points finish as a polygon", _modelPanel.FinishPicking());
            Annotation polygon = _modelPanel.AllAnnotations().First(a => a.Kind == AnnotationKind.Polygon);
            double polygonArea = Measure.PolygonArea(polygon.Path);
            Check($"measure: the polygon's area is that of its outline ({polygonArea:0.0} mm² for roughly 16 by 12.5 mm)",
                polygonArea > 180 && polygonArea < 225 && _modelPanel.DetailsOf(polygon).Contains("Area of the outline: " + Measure.SquareMillimetres(polygonArea))
                && Saved().Annotations.Any(a => a.Kind == AnnotationKind.Polygon && a.Path.Count == 4));
            await Frames(2);
            Check("measure: the area is on the polygon's name, and each side has its length",
                _labels.Entries.First(e => e.Id == polygon.Id && !e.Minor).Text.EndsWith(Measure.SquareMillimetres(polygonArea))
                && _labels.Entries.Count(e => e.Id == polygon.Id && e.Minor) == 4);
            await Snapshot("measure-2-distance-and-polygon");

            // ---- An angle: a point on one arm, the corner, a point on the other arm.
            Check("angle: it is added from the Measure menu (+ on Measurements opens it), at a corner or between two lines",
                MenuLineWords(MenuMeasure).Contains("Angle at a corner") && MenuLineWords(MenuMeasure).Contains("Angle between two lines"));
            Vector2 armA = Screen(-30f, -34f), cornerAt = Screen(-12f, -48f), armB = Screen(8f, -34f);
            TryPickSurface(armA, out Vector3 armAIn, out _);
            TryPickSurface(cornerAt, out Vector3 cornerIn, out _);
            TryPickSurface(armB, out Vector3 armBIn, out _);
            double expectedAngle = Measure.Angle(new List<double[]> { new double[] { armAIn.X, armAIn.Y, armAIn.Z }, new double[] { cornerIn.X, cornerIn.Y, cornerIn.Z }, new double[] { armBIn.X, armBIn.Y, armBIn.Z } });
            _modelPanel.StartPicking(AnnotationKind.Angle);
            bool asksArm = _modelPanel.PromptText.StartsWith("Click a point on the first arm");
            OnTap(armA);
            OnTap(armA);
            bool refusedSame = _modelPanel.PointsPicked == 1 && _modelPanel.PromptText.StartsWith("That spot is picked already");
            OnTap(cornerAt);
            bool asksOther = _modelPanel.PointsPicked == 2 && _modelPanel.PromptText.StartsWith("Now click a point on the other arm") && !_modelPanel.FinishPicking();
            Check("angle: it asks for a point on one arm, then the corner, then the other arm, and the same spot twice is refused",
                asksArm && refusedSame && asksOther && _modelPanel.IsPicking);
            OnTap(armB);
            Annotation? angle = _modelPanel.AllAnnotations().LastOrDefault(a => a.Kind == AnnotationKind.Angle);
            Check($"angle: the third point finishes it, the angle at the corner between the arms ({Measure.ShowAngle(expectedAngle)})",
                angle != null && !_modelPanel.IsPicking && angle.Path.Count == 3 && V(angle.Path[1]).DistanceTo(cornerIn) < 1e-3f
                && System.Math.Abs(Measure.Angle(angle.Path) - expectedAngle) < 1e-3 && expectedAngle > 20 && expectedAngle < 170 && !angle.Study && angle.Name == "Angle 1"
                && _modelPanel.DetailsOf(angle).StartsWith("Angle at the corner: " + Measure.ShowAngle(expectedAngle)) && _modelPanel.DetailsOf(angle).Contains("Arms: ")
                && Saved().Annotations.Any(a => a.Id == angle.Id && a.Kind == AnnotationKind.Angle && a.Path.Count == 3));
            await Frames(2);
            Check("angle: its name on the model carries the angle, and a right-click on either arm is on it",
                angle != null && _labels.Entries.First(e => e.Id == angle.Id && !e.Minor).Text == "Angle 1: " + Measure.ShowAngle(expectedAngle)
                && FeatureAt((armA + cornerAt) * 0.5f) == angle.Id && FeatureAt((armB + cornerAt) * 0.5f) == angle.Id && AnnotationLayer.HasFigures(angle));
            // For the picture the view is turned up from below, where the angle lies, and back again after.
            Quaternion angleTurnBefore = _rig.Orientation;
            Quaternion angleTurned = (angleTurnBefore * new Quaternion(Vector3.Right, 0.6f)).Normalized();
            _rig.TurnBy(0f, 0.6f, 0f);
            for (int i = 0; i < 600 && _rig.Orientation.AngleTo(angleTurned) > 1e-4f; i++) await Frames(1);
            await Snapshot("measure-3-angle");
            Basis angleBack = new(angleTurnBefore);
            _rig.LookFrom(angleBack.Z, angleBack.Y);
            for (int i = 0; i < 600 && _rig.Orientation.AngleTo(angleTurnBefore) > 1e-4f; i++) await Frames(1);
            Check("angle: the view turned for a picture is turned back", _rig.Orientation.AngleTo(angleTurnBefore) < 1e-3f);
            _modelPanel.MenuAction(angle!.Id, ModelPanel.MenuPlaceAgain);
            OnTap(Screen(-30f, -30f));
            OnTap(Screen(-12f, -44f));
            OnTap(Screen(6f, -30f));
            Check("angle: placed again, it is picked point by point as when it was added, and keeps its name",
                !_modelPanel.IsPicking && _modelPanel.AllAnnotations().Count(a => a.Kind == AnnotationKind.Angle) == 1 && _modelPanel.AllAnnotations().First(a => a.Id == angle.Id) is { Name: "Angle 1" } angleMoved
                && V(angleMoved.Path[1]).DistanceTo(cornerIn) > 0.5f);

            // An angle between two lines, which need not meet: four clicks, two for each line.
            Vector2[] lineSpots = { Screen(14f, -22f), Screen(34f, -22f), Screen(20f, -34f), Screen(38f, -46f) };
            List<double[]> linePicks = new();
            foreach (Vector2 spot in lineSpots)
            {
                TryPickSurface(spot, out Vector3 picked, out _);
                linePicks.Add(new double[] { picked.X, picked.Y, picked.Z });
            }
            double expectedLines = Measure.Angle(linePicks);
            _modelPanel.WantAngle(lines: true);
            bool asksFirstLine = _modelPanel.PromptText.StartsWith("Click where the first line starts");
            OnTap(lineSpots[0]);
            OnTap(lineSpots[0]);
            bool refusedNoLength = _modelPanel.PointsPicked == 1;
            OnTap(lineSpots[1]);
            OnTap(lineSpots[2]);
            bool asksSecondEnd = _modelPanel.PointsPicked == 3 && _modelPanel.IsPicking && _modelPanel.PromptText.StartsWith("Now click where the second line ends")
                && _modelPanel.Draft is { Path.Count: 4 } lineDraft && V(lineDraft.Path[2]) == V(lineDraft.Path[3]);
            OnTap(lineSpots[3]);
            Annotation? twoLines = _modelPanel.AllAnnotations().LastOrDefault(a => a.Kind == AnnotationKind.Angle);
            Check($"angle: between two lines, four clicks give the angle between their directions ({Measure.ShowAngle(expectedLines)}); a line of no length is refused",
                ModelPanel.AngleChoices.Length == 2 && asksFirstLine && refusedNoLength && asksSecondEnd && !_modelPanel.IsPicking
                && twoLines is { Path.Count: 4, Name: "Angle 2" } && System.Math.Abs(Measure.Angle(twoLines.Path) - expectedLines) < 1e-3 && expectedLines > 5 && expectedLines < 175
                && _modelPanel.DetailsOf(twoLines).StartsWith("Angle between the two lines: " + Measure.ShowAngle(expectedLines)) && _modelPanel.DetailsOf(twoLines).Contains("Lines: "));
            await Frames(2);
            Check("angle: between two lines, its name carries the angle, and a right-click on either line is on it",
                twoLines != null && _labels.Entries.First(e => e.Id == twoLines.Id && !e.Minor).Text == "Angle 2: " + Measure.ShowAngle(expectedLines)
                && FeatureAt((lineSpots[0] + lineSpots[1]) * 0.5f) == twoLines.Id && FeatureAt((lineSpots[2] + lineSpots[3]) * 0.5f) == twoLines.Id);
            Quaternion linesTurnBefore = _rig.Orientation;
            Quaternion linesTurned = (linesTurnBefore * new Quaternion(Vector3.Right, 0.6f)).Normalized();
            _rig.TurnBy(0f, 0.6f, 0f);
            for (int i = 0; i < 600 && _rig.Orientation.AngleTo(linesTurned) > 1e-4f; i++) await Frames(1);
            await Snapshot("measure-3b-angle-between-two-lines");
            Basis linesBack = new(linesTurnBefore);
            _rig.LookFrom(linesBack.Z, linesBack.Y);
            for (int i = 0; i < 600 && _rig.Orientation.AngleTo(linesTurnBefore) > 1e-4f; i++) await Frames(1);
            _modelPanel.MenuAction(twoLines!.Id, ModelPanel.MenuPlaceAgain);
            Check("angle: placed again, an angle between two lines asks for its two lines again", _modelPanel.IsPicking && _modelPanel.PromptText.Contains("Click where the first line starts"));
            _modelPanel.CancelPicking();

            // ---- Board measurements: two parallel plates closed on the scan along a direction.
            List<(string Way, string Text, bool Available, string Tip)> boardChoices = _modelPanel.BoardChoices();
            Check("board: it can be added, last under Measure, and offers six ways to set its direction, all open on a scan whose views are set up",
                MenuLineWords(MenuMeasure).Contains("Board: length and breadth") && boardChoices.Select(c => c.Way).SequenceEqual(BoardMeasure.Ways) && boardChoices.All(c => c.Available)
                && boardChoices[0].Text == "Greatest length" && boardChoices[^1].Text == "Along a line you pick…");
            int boardsBefore = _modelPanel.AllAnnotations().Count();
            _modelPanel.WantBoard(BoardMeasure.Greatest);
            await WaitForSurface();
            bool measuredAside = _modelPanel.BoardPending;
            for (int i = 0; i < 600 && _modelPanel.BoardPending; i++) await Frames(1);
            await Frames(2);
            Annotation? greatestBoard = _modelPanel.AllAnnotations().LastOrDefault(a => a.Kind == AnnotationKind.Board);
            double greatestReading = greatestBoard == null ? 0 : BoardMeasure.LengthOf(greatestBoard);
            Check($"board: the greatest length of a ball of radius 30 is its diameter ({greatestReading:0.00} mm), worked out aside ({measuredAside}), named for how it was measured, the plates touching two opposite points, and saved",
                greatestBoard != null && Mathf.Abs((float)greatestReading - 60f) < 0.3f && greatestBoard.Name == "Greatest length" && !greatestBoard.Study && !_modelPanel.BoardPending
                && V(greatestBoard.Path[0]).DistanceTo(-V(greatestBoard.Path[1])) < 0.5f && _modelPanel.DetailsOf(greatestBoard).StartsWith("Between the plates: " + Measure.Show(greatestReading))
                && Saved().Annotations.Any(a => a.Id == greatestBoard.Id && a.Board == greatestBoard.Board) && _modelPanel.AllAnnotations().Count() == boardsBefore + 1);
            _modelPanel.WantBoard(BoardMeasure.Superior);
            _modelPanel.FinishBoardNow();
            await Frames(2);
            Annotation? tallBoard = _modelPanel.AllAnnotations().LastOrDefault(a => a.Kind == AnnotationKind.Board);
            double[] superior = _modelPanel.Model!.Views.Orientation!.Superior;
            Check($"board: top to bottom, the plates close along the scan's superior direction from its set-up ({(tallBoard == null ? 0 : BoardMeasure.LengthOf(tallBoard)):0.00} mm)",
                tallBoard != null && tallBoard.Name == "Top to bottom" && BoardMeasure.FromWord(tallBoard.Board) is { Way: BoardMeasure.Superior } tall
                && System.Math.Abs(tall.Axis[0] * superior[0] + tall.Axis[1] * superior[1] + tall.Axis[2] * superior[2] - 1) < 1e-9 && Mathf.Abs((float)BoardMeasure.LengthOf(tallBoard) - 60f) < 0.3f);
            await Frames(2);
            Check("board: its name on the model carries the reading", greatestBoard != null && _labels.Entries.First(e => e.Id == greatestBoard.Id && !e.Minor).Text == "Greatest length: " + Measure.Show(greatestReading));
            await Snapshot("measure-4-board");
            _modelPanel.WantBoard(BoardMeasure.Breadth);
            _modelPanel.FinishBoardNow();
            await Frames(2);
            Annotation? wideBoard = _modelPanel.AllAnnotations().LastOrDefault(a => a.Kind == AnnotationKind.Board);
            double[]? greatestAxis = greatestBoard == null ? null : BoardMeasure.FromWord(greatestBoard.Board)?.Axis;
            Check("board: the greatest breadth is taken square to the greatest length",
                wideBoard != null && wideBoard.Name == "Greatest breadth" && greatestAxis != null && BoardMeasure.FromWord(wideBoard.Board) is { } wideRead
                && System.Math.Abs(wideRead.Axis[0] * greatestAxis[0] + wideRead.Axis[1] * greatestAxis[1] + wideRead.Axis[2] * greatestAxis[2]) < 1e-6 && Mathf.Abs((float)BoardMeasure.LengthOf(wideBoard) - 60f) < 0.5f);
            _modelPanel.WantBoard(BoardMeasure.Greatest);
            _modelPanel.FinishBoardNow();
            await Frames(2);
            Check("board: a second of the same way is numbered", _modelPanel.AllAnnotations().Last().Name == "Greatest length 2");
            _modelPanel.WantBoard(BoardMeasure.Line);
            bool asksLine = _modelPanel.IsPicking && _modelPanel.PromptText.StartsWith("Click where the line starts");
            TryPickSurface(Screen(-20f, 10f), out Vector3 lineFrom, out _);
            TryPickSurface(Screen(24f, -8f), out Vector3 lineTo, out _);
            OnTap(Screen(-20f, 10f));
            OnTap(Screen(24f, -8f));
            _modelPanel.FinishBoardNow();
            await Frames(2);
            Annotation? lineBoard = _modelPanel.AllAnnotations().LastOrDefault(a => a.Kind == AnnotationKind.Board);
            Vector3 lineWay = (lineTo - lineFrom).Normalized();
            Check("board: along a line, two clicks set the direction and the plates close on the whole scan, not on the line's ends",
                asksLine && !_modelPanel.IsPicking && lineBoard != null && lineBoard.Name == "Board length" && BoardMeasure.FromWord(lineBoard.Board) is { Way: BoardMeasure.Line } lineRead
                && new Vector3((float)lineRead.Axis[0], (float)lineRead.Axis[1], (float)lineRead.Axis[2]).DistanceTo(lineWay) < 1e-4f
                && BoardMeasure.LengthOf(lineBoard) > 59.0 && BoardMeasure.LengthOf(lineBoard) > lineFrom.DistanceTo(lineTo) + 10);
            Check("board: only one measured along a line can be placed again; the others are the scan's own",
                lineBoard != null && greatestBoard != null && _modelPanel.MenuFor(lineBoard.Id).Any(m => m.Id == ModelPanel.MenuPlaceAgain)
                && _modelPanel.MenuFor(greatestBoard.Id).All(m => m.Id != ModelPanel.MenuPlaceAgain));
            // Left as it was found for the checks that follow.
            foreach (Annotation board in _modelPanel.AllAnnotations().Where(a => a.Kind == AnnotationKind.Board).ToList())
            {
                _modelPanel.Select(board.Id);
                _modelPanel.DeleteSelected();
            }
            Check("board: deleted like any feature", _modelPanel.AllAnnotations().Count() == boardsBefore && Saved().Annotations.All(a => a.Kind != AnnotationKind.Board));

            // ---- Fitted shapes: a sphere, a circle and a plane, by least squares.
            Check("fit: it can be added, last under Measure, as a sphere, a circle, a plane or a cylinder", FitMeasure.Shapes.All(shape => MenuLineWords(MenuMeasure).Contains(FitMeasure.Title(shape))) && ModelPanel.FitChoices.Length == FitMeasure.Shapes.Length && FitMeasure.Shapes.Length == 4);
            int fitsBefore = _modelPanel.AllAnnotations().Count();
            _modelPanel.WantFit(FitMeasure.Sphere);
            bool asksSpread = _modelPanel.PromptText.StartsWith("Click spots spread over the rounded surface: 4 or more");
            Vector2[] sphereSpots = { Screen(-6f, 46f), Screen(10f, 52f), Screen(28f, 40f), Screen(44f, 24f), Screen(52f, 6f) };
            foreach (Vector2 spot in sphereSpots.Take(3)) OnTap(spot);
            bool tooFew = !_modelPanel.FinishPicking() && _modelPanel.IsPicking;
            foreach (Vector2 spot in sphereSpots.Skip(3)) OnTap(spot);
            bool liveFigure = _modelPanel.PromptText.StartsWith("5 spots: \u00d8 ");
            bool finished = _modelPanel.FinishPicking();
            Annotation? sphereFit = _modelPanel.AllAnnotations().LastOrDefault(a => a.Kind == AnnotationKind.Fit);
            FitMeasure.Fitted? sphereShape = sphereFit == null ? null : AnnotationLayer.FitOf(sphereFit);
            Check($"fit: a sphere fitted to five spots on the ball of radius 30 has its diameter ({sphereShape?.Diameter:0.00} mm) and its centre ({(sphereShape == null ? 0 : V(sphereShape.Centre).Length()):0.00} mm off), shown as the spots are picked; fewer than four will not do",
                asksSpread && tooFew && liveFigure && finished && sphereFit is { Name: "Sphere 1", Fit: FitMeasure.Sphere, Study: false } && sphereShape != null
                && Mathf.Abs((float)sphereShape.Diameter - 60f) < 0.6f && V(sphereShape.Centre).Length() < 0.5f
                && _modelPanel.DetailsOf(sphereFit).StartsWith("Diameter: " + Measure.Show(sphereShape.Diameter)) && Saved().Annotations.Any(a => a.Id == sphereFit.Id && a.Fit == FitMeasure.Sphere));
            _modelPanel.WantFit(FitMeasure.Circle);
            foreach (float rimAt in new[] { -40f, -20f, 0f, 20f, 40f }) OnTap(Screen(rimAt, 36f));
            _modelPanel.FinishPicking();
            Annotation? circleFit = _modelPanel.AllAnnotations().LastOrDefault(a => a.Kind == AnnotationKind.Fit && a.Fit == FitMeasure.Circle);
            FitMeasure.Fitted? circleShape = circleFit == null ? null : AnnotationLayer.FitOf(circleFit);
            double rimDiameter = 60.0 * System.Math.Cos(Mathf.DegToRad(36f));
            Check($"fit: a circle through five spots at one height round the ball is that height's ring ({circleShape?.Diameter:0.00} of {rimDiameter:0.00} mm), level",
                circleFit is { Name: "Circle 1" } && circleShape != null && System.Math.Abs(circleShape.Diameter - rimDiameter) < 0.6 && System.Math.Abs(circleShape.Normal[1]) > 0.999);
            _modelPanel.WantFit(FitMeasure.Plane);
            foreach (Vector2 spot in new[] { Screen(-44f, 4f), Screen(-52f, 18f), Screen(-40f, 26f), Screen(-34f, 12f) }) OnTap(spot);
            _modelPanel.FinishPicking();
            Annotation? planeFit = _modelPanel.AllAnnotations().LastOrDefault(a => a.Kind == AnnotationKind.Fit && a.Fit == FitMeasure.Plane);
            await Frames(2);
            Check("fit: a plane is named for its shape and its figure says how flat the spots are; each fit's name carries its figure",
                planeFit is { Name: "Plane 1" } && AnnotationLayer.ValueOf(planeFit).StartsWith("fits to ") && sphereFit != null && sphereShape != null
                && _labels.Entries.First(e => e.Id == sphereFit.Id && !e.Minor).Text == "Sphere 1: \u00d8 " + Measure.Show(sphereShape.Diameter));
            await Snapshot("measure-5-fit");
            _modelPanel.MenuAction(planeFit!.Id, ModelPanel.MenuPlaceAgain);
            Check("fit: placed again, it asks for the spots of its own shape", _modelPanel.IsPicking && _modelPanel.PromptText.Contains("Click spots over the flat surface"));
            _modelPanel.CancelPicking();
            foreach (Annotation fitted in _modelPanel.AllAnnotations().Where(a => a.Kind == AnnotationKind.Fit).ToList())
            {
                _modelPanel.Select(fitted.Id);
                _modelPanel.DeleteSelected();
            }
            Check("fit: deleted like any feature", _modelPanel.AllAnnotations().Count() == fitsBefore && Saved().Annotations.All(a => a.Kind != AnnotationKind.Fit));

            // ---- A cylinder, and shapes fitted to paint (D-150).
            _modelPanel.WantFit(FitMeasure.Cylinder);
            bool asksShaft = _modelPanel.PromptText.StartsWith("Click spots round the shaft and along it: 6 or more");
            // Two rings of the ball, 30° above and below its middle, lie on one cylinder: of radius 30 cos 30° about the upright axis, 30 long between them.
            Vector2[] shaftSpots = { Screen(-50f, 30f), Screen(-15f, 30f), Screen(15f, 30f), Screen(50f, 30f), Screen(-50f, -30f), Screen(-30f, -30f), Screen(-10f, -30f), Screen(48f, -30f) };
            foreach (Vector2 spot in shaftSpots.Take(5)) OnTap(spot);
            bool cylinderTooFew = !_modelPanel.FinishPicking() && _modelPanel.IsPicking;
            foreach (Vector2 spot in shaftSpots.Skip(5)) OnTap(spot);
            bool cylinderLive = _modelPanel.PromptText.StartsWith("8 spots: \u00d8 ");
            _modelPanel.FinishPicking();
            Annotation? cylinderFit = _modelPanel.AllAnnotations().LastOrDefault(a => a.Kind == AnnotationKind.Fit && a.Fit == FitMeasure.Cylinder);
            FitMeasure.Fitted? cylinderShape = cylinderFit == null ? null : AnnotationLayer.FitOf(cylinderFit);
            double shaftDiameter = 60.0 * System.Math.Cos(Mathf.DegToRad(30f));
            await Frames(2);
            MeshInstance3D? tube = _annotationLayer.GetNodeOrNull<Node3D>("f_" + cylinderFit?.Id)?.GetNodeOrNull<MeshInstance3D>("fill");
            Check($"fit: a cylinder through spots on two rings of the ball is the cylinder through them (\u00d8 {cylinderShape?.Diameter:0.00} of {shaftDiameter:0.00} mm, {cylinderShape?.Length:0.0} of 30 mm long), upright; five spots will not do",
                asksShaft && cylinderTooFew && cylinderLive && cylinderFit is { Name: "Cylinder 1", Study: false } && cylinderShape != null
                && System.Math.Abs(cylinderShape.Diameter - shaftDiameter) < 0.8 && System.Math.Abs(cylinderShape.Normal[1]) > 0.998 && System.Math.Abs(cylinderShape.Length - 30) < 1.5
                && _modelPanel.DetailsOf(cylinderFit).Contains("Length of the fit along its axis: ") && _modelPanel.DetailsOf(cylinderFit).StartsWith("Diameter: " + Measure.Show(cylinderShape.Diameter))
                && Saved().Annotations.Any(a => a.Id == cylinderFit.Id && a.Fit == FitMeasure.Cylinder && a.Path.Count == 8));
            Check("fit: a cylinder is drawn as a see-through tube along its axis, with its axis, plainly not bone",
                tube is { Mesh: CylinderMesh { CapTop: false } } && tube.Basis.Y.Normalized().Dot(V(cylinderShape!.Normal)) > 0.999f
                && _labels.Entries.First(e => e.Id == cylinderFit!.Id && !e.Minor).Text == "Cylinder 1: \u00d8 " + Measure.Show(cylinderShape.Diameter));
            await Snapshot("measure-6-cylinder");
            _modelPanel.Select(cylinderFit!.Id);
            _modelPanel.DeleteSelected();

            // Fitting to the painted band from the brush's checks: offered on its right-click, and as the last line of "+ Fit…".
            List<(int Id, string Text, bool Available)> brushMenu = _modelPanel.MenuFor(brushed.Id);
            _modelPanel.Select(brushed.Id);
            List<(string Text, bool Available, string Tip)> fitLines = _modelPanel.FitMenuLines();
            _modelPanel.MenuAction(brushed.Id, ModelPanel.MenuFitPaint);
            bool shapesOffered = _modelPanel.PaintFitMenuIsOpen && _modelPanel.PaintFitMenuItems.SequenceEqual(new[] { "Sphere", "Circle", "Plane", "Cylinder" });
            _modelPanel.ClosePaintFitMenu();
            Check("fit to paint: a painted area's right-click offers to fit a shape to its paint, a sphere, circle, plane or cylinder; so does \"+ Fit…\", for the painted area chosen",
                brushMenu.Any(m => m.Id == ModelPanel.MenuFitPaint && m.Text == ModelPanel.MenuFitPaintText && m.Available) && shapesOffered
                && fitLines.Count == 5 && fitLines[4].Text == $"{ModelPanel.FitPaintText} ({brushed.Name})" && fitLines[4].Available && fitLines.Take(4).All(l => l.Available));
            int beforePaintFits = _modelPanel.AllAnnotations().Count();
            bool fittedToPaint = _modelPanel.FitToPaint(brushed.Id, FitMeasure.Sphere);
            Annotation? paintSphere = _modelPanel.AllAnnotations().LastOrDefault(a => a.Kind == AnnotationKind.Fit);
            FitMeasure.Fitted? paintShape = paintSphere == null ? null : AnnotationLayer.FitOf(paintSphere, _surface);
            int paintedPoints = Measure.FromRuns(brushed.Painted, _surface!.PointCount).Count;
            Check($"fit to paint: a sphere fitted to every point of the paint ({paintedPoints}) is the ball's (\u00d8 {paintShape?.Diameter:0.000} mm); it keeps a copy of the paint and no spots",
                fittedToPaint && paintSphere is { Name: "Sphere 1", Study: false } && FitMeasure.FromPaint(paintSphere) && paintSphere.Painted.SequenceEqual(brushed.Painted)
                && !ReferenceEquals(paintSphere.Painted, brushed.Painted) && paintShape != null && paintShape.Spots == paintedPoints
                && System.Math.Abs(paintShape.Diameter - 60) < 0.1 && V(paintShape.Centre).Length() < 0.1 && _modelPanel.AllAnnotations().Count() == beforePaintFits + 1
                && Saved().Annotations.Any(a => a.Id == paintSphere.Id && a.Fit == FitMeasure.Sphere && a.Path.Count == 0 && a.Painted.SequenceEqual(brushed.Painted)));
            Check("fit to paint: its details say it was fitted to the painted surface, and that changing the paint does not change it; it has no place to pick again",
                paintSphere != null && _modelPanel.DetailsOf(paintSphere).StartsWith("Diameter: ") && _modelPanel.DetailsOf(paintSphere).Contains($"The painted surface ({paintedPoints:N0} points) lies ")
                && _modelPanel.DetailsOf(paintSphere).Contains("does not change it") && _modelPanel.MenuFor(paintSphere.Id).All(m => m.Id != ModelPanel.MenuPlaceAgain)
                && _modelPanel.MenuFor(paintSphere.Id).Any(m => m.Id == ModelPanel.MenuFigures) && AnnotationLayer.ValueOf(paintSphere, _surface).StartsWith("\u00d8 "));
            _modelPanel.FitToPaint(brushed.Id, FitMeasure.Plane);
            Annotation? paintPlane = _modelPanel.AllAnnotations().LastOrDefault(a => a.Kind == AnnotationKind.Fit && a.Fit == FitMeasure.Plane);
            await Frames(2);
            Check("fit to paint: a plane fitted to the curved band says how far from flat it is; each fit to paint draws its shape and carries its figure",
                paintPlane is { Name: "Plane 1" } && AnnotationLayer.FitOf(paintPlane, _surface) is { Rms: > 0.05 } && _modelPanel.DetailsOf(paintPlane).Contains("fitted to the painted surface")
                && _labels.Entries.Any(e => e.Id == paintPlane.Id && !e.Minor && e.Text.StartsWith("Plane 1: fits to "))
                && _annotationLayer.GetNodeOrNull<Node3D>("f_" + paintSphere!.Id)?.GetNodeOrNull("fill") != null);
            await Snapshot("measure-7-fit-to-paint");
            foreach (Annotation fitted in _modelPanel.AllAnnotations().Where(a => a.Kind == AnnotationKind.Fit).ToList())
            {
                _modelPanel.Select(fitted.Id);
                _modelPanel.DeleteSelected();
            }
            Check("fit to paint: deleting the fits leaves the painted area as it was", _modelPanel.AllAnnotations().Count() == beforePaintFits && Saved().Annotations.All(a => a.Kind != AnnotationKind.Fit)
                && _modelPanel.AllAnnotations().Any(a => a.Id == brushed.Id && a.Painted.Count > 0));

            // ---- Heights: above a plane through three points, from a line (a subtense), above a feature's plane (D-151).
            int beforeHeights = _modelPanel.AllAnnotations().Count();
            List<(string Text, bool Available)> heightLines = _modelPanel.HeightMenuLines();
            Check("height: it can be added, last under Measure: above a plane through three points, from a line, or (greyed while there is none) above a plane a feature gives",
                MenuLineWords(MenuMeasure).Contains("Height from a plane") && MenuLineWords(MenuMeasure).Contains("Height from a line") && heightLines.Count == 3 && heightLines[0] == (ModelPanel.HeightChoices[0].Text, true) && heightLines[1] == (ModelPanel.HeightChoices[1].Text, true)
                && heightLines[2] == (ModelPanel.HeightFromNoneText, false));
            _modelPanel.WantHeight(HeightMeasure.Plane);
            bool asksPlane = _modelPanel.PromptText.StartsWith("Click the first of three points to lay the plane through");
            foreach (Vector2 spot in new[] { Screen(-22f, 12f), Screen(0f, 30f), Screen(22f, 12f) }) OnTap(spot);
            bool asksPoint = _modelPanel.PromptText.StartsWith("Now click the point to measure: its height above the plane") && _modelPanel.IsPicking;
            OnTap(Screen(-2f, 18f));
            Annotation? planeHeight = _modelPanel.AllAnnotations().LastOrDefault(a => a.Kind == AnnotationKind.Height);
            HeightMeasure.Measured? planeMeasured = planeHeight == null ? null : HeightMeasure.Of(planeHeight);
            float expectedHeight = 0f;
            if (planeHeight is { Path.Count: 4 })
            {
                Vector3 planeCorner = V(planeHeight.Path[0]), planeNormal = (V(planeHeight.Path[1]) - planeCorner).Cross(V(planeHeight.Path[2]) - planeCorner).Normalized();
                expectedHeight = Mathf.Abs(planeNormal.Dot(V(planeHeight.Path[3]) - planeCorner));
            }
            Check($"height: three points lay a plane and the fourth is measured from it, finishing by itself: its height ({planeMeasured?.Height:0.000} mm) is the square distance, worked out apart ({expectedHeight:0.000} mm)",
                asksPlane && asksPoint && !_modelPanel.IsPicking && planeHeight is { Name: "Height 1", Height: HeightMeasure.Plane, Study: false, Path.Count: 4 } && planeMeasured != null
                && expectedHeight > 1f && Mathf.Abs((float)planeMeasured.Height - expectedHeight) < 1e-3f && V(planeHeight.Start).DistanceTo(V(planeHeight.Path[3])) < 1e-4f
                && Saved().Annotations.Any(a => a.Id == planeHeight.Id && a.Height == HeightMeasure.Plane && a.Path.Count == 4));
            await Frames(2);
            Check("height: its name carries the height, its details say how it was measured, and the plane is drawn see-through",
                planeHeight != null && planeMeasured != null && _labels.Entries.Any(e => e.Id == planeHeight.Id && !e.Minor && e.Text == "Height 1: " + Measure.Show(planeMeasured.Height))
                && _modelPanel.DetailsOf(planeHeight).StartsWith("Height above the plane: " + Measure.Show(planeMeasured.Height)) && _modelPanel.DetailsOf(planeHeight).Contains("three points picked first")
                && _annotationLayer.GetNodeOrNull<Node3D>("f_" + planeHeight.Id)?.GetNodeOrNull("fill") != null && AnnotationLayer.HasFigures(planeHeight));
            // Straight to the panel, at places a tap need not reach: three points on one line lay no plane; a spot picked twice is refused.
            _modelPanel.WantHeight(HeightMeasure.Plane);
            _modelPanel.Picked(new Vector3(0f, 0f, 30f), Vector3.Back);
            _modelPanel.Picked(new Vector3(0f, 0f, 30f), Vector3.Back);
            bool samePlaneSpot = _modelPanel.PromptText.StartsWith("That spot is picked already");
            _modelPanel.Picked(new Vector3(5f, 0f, 30f), Vector3.Back);
            _modelPanel.Picked(new Vector3(10f, 0f, 30f), Vector3.Back);
            bool lineRefused = _modelPanel.PromptText.StartsWith("Those three points lie on one line") && _modelPanel.IsPicking && _modelPanel.Draft is { Path.Count: 2 };
            _modelPanel.CancelPicking();
            Check("height: a plane's spot picked twice is refused, and three points on one line are taken back, the view saying why", samePlaneSpot && lineRefused);
            _modelPanel.WantHeight(HeightMeasure.Line);
            bool asksChord = _modelPanel.PromptText == "Click where the chord starts.";
            foreach (Vector2 spot in new[] { Screen(-40f, 0f), Screen(40f, 0f), Screen(0f, 5f) }) OnTap(spot);
            Annotation? subtense = _modelPanel.AllAnnotations().LastOrDefault(a => a.Kind == AnnotationKind.Height && a.Height == HeightMeasure.Line);
            HeightMeasure.Measured? subtenseMeasured = subtense == null ? null : HeightMeasure.Of(subtense);
            // Across the ball's front at its middle, 30 sin 40° each side: the chord is 38.6 long and 30 cos 40° in front of the centre.
            float subtenseWanted = subtense is { Path.Count: 3 } ? new Vector2(V(subtense.Path[2]).Y, V(subtense.Path[2]).Z - 30f * Mathf.Cos(Mathf.DegToRad(40f))).Length() : 0f;
            Check($"subtense: from a chord across the ball, a point's distance from it ({subtenseMeasured?.Height:0.00} of about {subtenseWanted:0.00} mm), with the chord ({subtenseMeasured?.Chord:0.0} mm) and the foot about halfway ({subtenseMeasured?.Fraction:0.000})",
                asksChord && subtense is { Name: "Subtense 1", Path.Count: 3 } && subtenseMeasured != null && Mathf.Abs((float)subtenseMeasured.Height - subtenseWanted) < 0.15f
                && Mathf.Abs((float)subtenseMeasured.Chord - 60f * Mathf.Sin(Mathf.DegToRad(40f))) < 0.2f && System.Math.Abs(subtenseMeasured.Fraction - 0.5) < 0.01
                && _modelPanel.DetailsOf(subtense).StartsWith("Subtense: " + Measure.Show(subtenseMeasured.Height)) && _modelPanel.DetailsOf(subtense).Contains("Chord: " + Measure.Show(subtenseMeasured.Chord)));
            // A plane fitted to spots, and a circle round a rim, give planes to measure from.
            _modelPanel.WantFit(FitMeasure.Plane);
            foreach (Vector2 spot in new[] { Screen(-44f, 4f), Screen(-52f, 18f), Screen(-40f, 26f), Screen(-34f, 12f) }) OnTap(spot);
            _modelPanel.FinishPicking();
            Annotation? referencePlane = _modelPanel.AllAnnotations().LastOrDefault(a => a.Kind == AnnotationKind.Fit && a.Fit == FitMeasure.Plane);
            _modelPanel.WantFit(FitMeasure.Circle);
            foreach (float rimAt in new[] { -40f, -20f, 0f, 20f, 40f }) OnTap(Screen(rimAt, 36f));
            _modelPanel.FinishPicking();
            List<string> planeTexts = _modelPanel.PlanesToMeasureFrom().Select(p => p.Text).ToList();
            List<(int Id, string Text, bool Available)> planeMenu = referencePlane == null ? new() : _modelPanel.MenuFor(referencePlane.Id);
            Check("height: a fitted plane, and a fitted circle's plane, are offered to measure from, in \"+ Height…\" and on the plane's right-click",
                planeTexts.SequenceEqual(new[] { "Above Plane 1 (a fitted plane)", "Above the plane of Circle 1 (a fitted circle)" })
                && _modelPanel.HeightMenuLines().Skip(2).Select(l => l.Text).SequenceEqual(planeTexts) && planeMenu.Any(m => m.Id == ModelPanel.MenuHeightFrom && m.Available)
                && (subtense == null || _modelPanel.MenuFor(subtense.Id).All(m => m.Id != ModelPanel.MenuHeightFrom)));
            _modelPanel.MenuAction(referencePlane!.Id, ModelPanel.MenuHeightFrom);
            bool asksAbove = _modelPanel.PromptText == "Click the point to measure: its height above Plane 1, square to it." && _modelPanel.IsPicking;
            OnTap(Screen(-30f, 40f));
            Annotation? aboveFit = _modelPanel.AllAnnotations().LastOrDefault(a => a.Kind == AnnotationKind.Height && a.Height == HeightMeasure.Taken);
            FitMeasure.Fitted? referenceFit = AnnotationLayer.FitOf(referencePlane);
            float aboveWanted = aboveFit is { Path.Count: 4 } && referenceFit != null ? Mathf.Abs(V(referenceFit.Normal).Dot(V(aboveFit.Path[3]) - V(referenceFit.Centre))) : 0f;
            HeightMeasure.Measured? aboveMeasured = aboveFit == null ? null : HeightMeasure.Of(aboveFit);
            Check($"height: above a fitted plane, one click measures it ({aboveMeasured?.Height:0.000} mm; from the fit itself {aboveWanted:0.000} mm), named for the plane, which is copied into it",
                asksAbove && aboveFit is { Name: "Height above Plane 1", Path.Count: 4 } && aboveMeasured != null && aboveWanted > 1f && Mathf.Abs((float)aboveMeasured.Height - aboveWanted) < 1e-3f
                && _modelPanel.DetailsOf(aboveFit).Contains("taken from another feature"));
            Vector3 aboveFirst = V(aboveFit!.Path[0]);
            _modelPanel.MenuAction(aboveFit.Id, ModelPanel.MenuPlaceAgain);
            bool againAsksPoint = _modelPanel.PromptText.Contains("Click the point to measure: its height above the plane") && _modelPanel.PromptText.StartsWith("Placing Height above Plane 1 again.");
            OnTap(Screen(-26f, 50f));
            Annotation aboveNow = _modelPanel.AllAnnotations().First(a => a.Id == aboveFit.Id);
            await Frames(2);
            await Snapshot("measure-8-heights");
            _modelPanel.Select(referencePlane.Id);
            _modelPanel.DeleteSelected();
            Check("height: placed again, a height above a feature's plane asks only for its point and keeps the plane; deleting the fitted plane leaves it as it was",
                againAsksPoint && aboveNow.Path.Count == 4 && V(aboveNow.Path[0]).DistanceTo(aboveFirst) < 1e-5f && V(aboveNow.Path[3]).DistanceTo(V(aboveFit.Path[3])) < 1e-5f
                && aboveNow.Name == "Height above Plane 1" && HeightMeasure.Of(aboveNow) is { } stillMeasured && Mathf.Abs((float)stillMeasured.Height - Mathf.Abs(V(referenceFit!.Normal).Dot(V(aboveNow.Path[3]) - V(referenceFit.Centre)))) < 1e-3f
                && _modelPanel.AllAnnotations().All(a => a.Id != referencePlane.Id));
            foreach (Annotation measuredHere in _modelPanel.AllAnnotations().Where(a => a.Kind is AnnotationKind.Height or AnnotationKind.Fit).ToList())
            {
                _modelPanel.Select(measuredHere.Id);
                _modelPanel.DeleteSelected();
            }
            Check("height: deleted like any feature", _modelPanel.AllAnnotations().Count() == beforeHeights && Saved().Annotations.All(a => a.Kind is not (AnnotationKind.Height or AnnotationKind.Fit)));

            // ---- About this scan: the whole scan's figures on one page (D-152).
            string ballId = _specimenOnShow!.Id;
            List<(int Id, string Text, bool Available)> ballMenu = ScanMenuNow(ballId);
            _menuScan = ballId;
            MenuChosen(ScanAbout);
            bool aboutOpen = AboutIsOpen;
            FinishAboutNow();
            await Frames(2);
            string about = AboutTextNow;
            bool setUpNow = _modelPanel.Model?.Views.Orientation != null;
            // The test ball: 180 rings of 180, stopping just short of the poles, so open there: two holes of 180 edges each.
            Check($"about: \"{AboutText}\" on a scan's menu opens a page of its figures, worked out from its surface: 64,800 triangles on 32,580 points, open at the poles (360 edges), so no volume",
                ballMenu.Any(m => m.Id == ScanAbout && m.Text == AboutText && m.Available) && aboutOpen && _aboutFigures is { Triangles: 64800, Points: 32580, OpenEdges: 360, Pieces: 1 }
                && about.Contains("\nFineness\n64,800 triangles, 32,580 points\n") && about.Contains("Volume: not given. The scan is open (360 edges border one triangle only") && about.Contains("In one piece.")
                && about.Contains("Open edges: 360") && !_aboutCopy.Disabled);
            double sphereArea = 4 * Mathf.Pi * 900.0;
            Check($"about: the ball's area is a sphere's of radius 30 ({_aboutFigures?.Area:0} of {sphereArea:0} mm\u00b2), and its greatest length, breadth and the size across both are its diameter ({_aboutFigures?.GreatestLength:0.00}, {_aboutFigures?.GreatestBreadth:0.00}, {_aboutFigures?.Across:0.00} mm)",
                _aboutFigures != null && System.Math.Abs(_aboutFigures.Area / sphereArea - 1) < 0.005 && System.Math.Abs(_aboutFigures.GreatestLength - 60) < 0.05
                && System.Math.Abs(_aboutFigures.GreatestBreadth - 60) < 0.1 && System.Math.Abs(_aboutFigures.Across - 60) < 0.2
                && about.Contains("Greatest length: " + Measure.Show(_aboutFigures.GreatestLength)) && about.Contains("Area: " + Measure.ShowArea(_aboutFigures.Area))
                && (setUpNow ? about.Contains("Along its set-up directions: top to bottom ") : about.Contains("Along the body's directions: once its views are set up.")));
            Check($"about: the page, its buttons and its title fit inside the app's window ({_aboutWindow!.Size.X} x {_aboutWindow.Size.Y} at {_aboutWindow.Position.Y}; the window {GetViewport().GetVisibleRect().Size.Y} high), its text scrolling",
                AboutFitsInWindow() && _aboutText.ScrollActive);
            Check("about: the page heads with the scan's name and its record: what it is, where it is from, and its units",
                _specimenOnShow != null && about.StartsWith(ScanListName(_specimenOnShow) + "\n\nRecord\n") && about.Contains("Units: ") && _aboutWindow!.Title == "About this scan: " + ScanListName(_specimenOnShow)
                && about.IndexOf("\nSize\n", System.StringComparison.Ordinal) > about.IndexOf("\nRecord\n", System.StringComparison.Ordinal));
            await Snapshot("about-1-this-scan");
            SetUnits(LengthUnit.Inches);
            PollAbout();
            bool inInches = AboutTextNow.Contains("Greatest length: " + Measure.Show(_aboutFigures!.GreatestLength)) && AboutTextNow.Contains(" in");
            SetUnits(LengthUnit.Millimetres);
            PollAbout();
            Check("about: switching the units fills the page again in them", inInches && AboutTextNow.Contains("Greatest length: " + Measure.Show(_aboutFigures!.GreatestLength)) && AboutTextNow.Contains(" mm"));
            _aboutWindow!.Hide();

            // ---- The table of measurements (D-153).
            int beforeTable = _modelPanel.AllAnnotations().Count();
            _modelPanel.StartPicking(AnnotationKind.Distance);
            _modelPanel.Picked(new Vector3(0f, 0f, 30f), Vector3.Back);
            _modelPanel.Picked(new Vector3(6f, 8f, 30f), Vector3.Back);
            _modelPanel.FinishPicking();
            Annotation tableDistance = _modelPanel.AllAnnotations().Last();
            _modelPanel.Rename("Width, \"front\"");
            List<(int Id, string Text, bool Available)> scanLines = ScanMenuNow(_specimenOnShow!.Id);
            // The table opens where it was last shown; at first, and here, widening the right edge (M12-table).
            _tableAsWindow = false;
            bool leftOpenBefore = !_leftDock.Collapsed;
            float rightWidthBefore = _rightDock.Width;
            bool centredBefore = _rig.IsCentred;
            float boneXBefore = _rig.Camera.UnprojectPosition(_rig.Pivot).X;
            _modelPanel.MenuAction(tableDistance.Id, ModelPanel.MenuTable);
            bool tableOpen = _tableInPanel && _tablePanelHome.IsVisibleInTree() && !_modelPanel.Parts.IsVisibleInTree();
            _surfaceTask?.Wait();
            PollSurface();
            PollMeasurementTable();
            await Frames(2);
            List<Annotation> listed = _modelPanel.AllAnnotations().ToList();
            List<TreeItem> tableItems = _tableTree.GetRoot()?.GetChildren().ToList() ?? new();
            TreeItem? distanceRow = tableItems.FirstOrDefault(r => r.GetText(0) == "Width, \"front\"");
            Check($"table: \"{TableText}\" on a scan's menu and on a feature's right-click opens a table of every feature ({_tableRows.Count} of {listed.Count}), in the features list's order, in place of the right edge's parts",
                scanLines.Any(m => m.Id == ScanTable && m.Text == TableText && m.Available) && tableOpen && _tableRows.SequenceEqual(listed.Select(a => a.Id))
                && tableItems.Count == listed.Count && _rightDock.Title == "Table of measurements" && _tableScan.Text == ScanListName(_specimenOnShow!));
            PollMeasurementTable();
            await Frames(3);
            Vector2 boneOnScreen = _rig.Camera.UnprojectPosition(_rig.Pivot);
            Check($"table: the right edge widens for it ({rightWidthBefore:0} to {_rightDock.Width:0} px), the Skeleton folds to its rail, and the view stays beside it ({_viewArea.Size.X:0} px), the bone slid into its middle ({boneOnScreen.X:0} in {_viewArea.GetGlobalRect().Position.X:0} to {_viewArea.GetGlobalRect().End.X:0})",
                _rightDock.Width > rightWidthBefore + 200f && (!leftOpenBefore || _leftDock.Collapsed) && _leftRail.IsVisibleInTree() && _viewArea.Size.X >= 300f
                && Mathf.Abs(boneOnScreen.X - boneXBefore - (_viewArea.GetGlobalRect().GetCenter().X - GetViewport().GetVisibleRect().Size.X * 0.5f)) < 30f);
            Check("table: a distance's row gives its kind, its length as the model shows it, and its other figures",
                distanceRow != null && distanceRow.GetText(1) == "distance" && distanceRow.GetText(2) == Measure.Show(10.0) && distanceRow.GetText(3) == "overall"
                && tableItems.Any(r => r.GetText(1) == "point" && r.GetText(2) == "position"
                    && r.GetText(3).StartsWith(_modelPanel.Model?.Views.Orientation != null ? "right " : "x ")));
            await Snapshot("table-1-measurements");
            // Narrowed to one kind, grouped by kind, a column left out, sorted by name.
            _tableKinds.ButtonAt(1).EmitSignal(BaseButton.SignalName.Pressed);
            List<string> lengthsOnly = _tableRows.ToList();
            _tableKinds.ButtonAt(0).EmitSignal(BaseButton.SignalName.Pressed);
            Check($"table: the kinds row narrows it to one kind ({lengthsOnly.Count} lengths of {listed.Count}) and All brings every row back; All says how many",
                lengthsOnly.Count > 0 && lengthsOnly.Count < listed.Count && lengthsOnly.All(id => MeasurementTable.GroupOf(listed.First(a => a.Id == id).Kind) == "Lengths")
                && _tableRows.Count == listed.Count && _tableKinds.ButtonAt(0).Text == $"All {listed.Count}");
            _tableGroupButton.ButtonPressed = true;
            _tableGroupButton.EmitSignal(BaseButton.SignalName.Pressed);
            List<string> groupHeads = _tableTree.GetRoot()!.GetChildren().Select(r => r.GetText(0)).ToList();
            bool groupedRows = _tableRows.Count == listed.Count && groupHeads.Count >= 2 && groupHeads.All(h => MeasurementTable.Groups.Any(g => h.StartsWith(g.ToUpperInvariant())));
            _tableGroupButton.ButtonPressed = false;
            _tableGroupButton.EmitSignal(BaseButton.SignalName.Pressed);
            Check($"table: Group by kind puts the rows under a heading for each kind ({string.Join(", ", groupHeads)}), and back", groupedRows && _tableTree.GetRoot()!.GetChildCount() == listed.Count);
            TableColumnChosen(3);
            bool fewer = _tableTree.Columns == TableColumns.Length - 1 && MenuLineWords(_columnsMenu).Count == TableColumns.Length - 1 && !_bar.LinesOf(_columnsMenu).First(l => l.Id == BarTableColumn + 3).On;
            TableColumnChosen(3);
            SortTableBy(0);
            List<string> sortedNames = _tableTree.GetRoot()!.GetChildren().Select(r => r.GetText(0)).ToList();
            bool sortedUp = sortedNames.SequenceEqual(sortedNames.OrderBy(n => n, System.StringComparer.CurrentCultureIgnoreCase)) && _tableTree.GetColumnTitle(0).EndsWith("▴");
            SortTableBy(0);
            SortTableBy(0);
            Check("table: Columns… leaves a column out and brings it back; a click on a column's title sorts by it, and the third click goes back to the list's order",
                fewer && _tableTree.Columns == TableColumns.Length && sortedUp && _tableSortColumn == -1 && _tableRows.SequenceEqual(listed.Select(a => a.Id)));
            // A row clicked: its figures, buttons and note under the table, and the feature chosen on the bone too.
            TableRowPicked(tableDistance.Id);
            Check("table: a row clicked shows its figures, its buttons and its note under the table, and is chosen on the bone as in the list",
                _tableChosen.IsVisibleInTree() && _tableChosenTitle.Text.StartsWith("Width") && _tableChosenFigures.Text.Length > 0 && _tableNoteField.IsVisibleInTree()
                && _tableRename.Visible && _tableDelete.Visible && _modelPanel.SelectedId == tableDistance.Id);
            string tableFile = Path.Combine(project, "measurements-test.csv");
            bool tableSaved = SaveMeasurementTable(Path.Combine(project, "measurements-test"));
            byte[] tableBytes = File.Exists(tableFile) ? File.ReadAllBytes(tableFile) : System.Array.Empty<byte>();
            string[] tableLines = File.Exists(tableFile) ? File.ReadAllText(tableFile).Split('\n', System.StringSplitOptions.RemoveEmptyEntries) : System.Array.Empty<string>();
            string scanField = MeasurementTable.Field(ScanListName(_specimenOnShow!));
            Check($"table: saved as a CSV file (\".csv\" added), marked as UTF-8 for spreadsheets, a row for each figure in millimetres, the name quoted ({tableLines.Length} lines)",
                tableSaved && tableBytes.Length > 3 && tableBytes[0] == 0xEF && tableBytes[1] == 0xBB && tableBytes[2] == 0xBF
                && tableLines[0].TrimStart('\uFEFF') == "scan,feature,kind,figure,value,unit,x_mm,y_mm,z_mm,axes,scale,note"
                && tableLines.Any(l => l.StartsWith(scanField + ",\"Width, \"\"front\"\"\",distance,overall," + (10 * Measure.ModelScale).ToString("0.#####", System.Globalization.CultureInfo.InvariantCulture) + ",mm,"))
                && _lastNotice.StartsWith("Saved measurements-test.csv: "));
            string oneFeature = MeasurementText('\t', new[] { tableDistance });
            Check("table: copied, the same rows separated by tabs, for pasting into a spreadsheet; one feature's figures alone for Copy its figures",
                MeasurementText('\t').Split('\n')[0] == "scan\tfeature\tkind\tfigure\tvalue\tunit\tx_mm\ty_mm\tz_mm\taxes\tscale\tnote" && MeasurementText('\t').Contains("\tdistance\toverall\t")
                && oneFeature.Contains("\tdistance\toverall\t") && oneFeature.Split('\n', System.StringSplitOptions.RemoveEmptyEntries).Skip(1).All(l => l.Contains("Width")));
            TableRowChosen(_tableRows.IndexOf(listed[0].Id));
            Check("table: a double-click on a row goes to its feature", _modelPanel.SelectedId == listed[0].Id);
            SetUnits(LengthUnit.Inches);
            PollMeasurementTable();
            bool tableInches = _tableTree.GetRoot()!.GetChildren().First(r => r.GetText(0).StartsWith("Width")).GetText(2) == Measure.Show(10.0) && Measure.Show(10.0).Contains(" in");
            SetUnits(LengthUnit.Millimetres);
            // As a window of its own: the right edge comes back as it was.
            _tableToWindow.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(2);
            bool asWindow = _tableWindow is { Visible: true } && !_tableInPanel && _rig.IsCentred == centredBefore && Mathf.Abs(_rig.Camera.UnprojectPosition(_rig.Pivot).X - boneXBefore) < 2f && _modelPanel.Parts.IsVisibleInTree() && Mathf.Abs(_rightDock.Width - rightWidthBefore) < 1f
                && _rightDock.Title == "View and measurements" && _leftDock.Collapsed == !leftOpenBefore && _tableWindow.Title == "Table of measurements: " + ScanListName(_specimenOnShow!)
                && _tableWindowHome.IsAncestorOf(_tableBox) && !_tableToWindow.Visible && _tableAsWindow;
            _modelPanel.Select(tableDistance.Id);
            _modelPanel.DeleteSelected();
            Check($"table: ⧉ opens it as a window, the right edge and the Skeleton back as they were; it follows the units, and a feature deleted leaves it at once; it fits inside the app's window ({_tableWindow!.Size.X} x {_tableWindow.Size.Y})",
                asWindow && tableInches && _tableRows.Count == listed.Count - 1 && !_tableRows.Contains(tableDistance.Id) && _modelPanel.AllAnnotations().Count() == beforeTable
                && TableFitsInWindow());
            await Snapshot("table-2-window");
            _tableWindow.Hide();
            _tableAsWindow = false;

            // ---- Undo and redo. Everything done here is taken back again at the end.
            string settingsBeforeUndo = File.ReadAllText(ballSettings);
            int countBeforeUndo = Saved().Annotations.Count;
            Annotation Now(string id) => _modelPanel.AllAnnotations().First(a => a.Id == id);
            _modelPanel.StartPicking(AnnotationKind.Point);
            OnTap(Screen(30f, 40f));
            string extraId = _modelPanel.SelectedId;
            string firstName = Now(extraId).Name, firstColour = Now(extraId).Colour;
            _modelPanel.Rename("Tu");
            _modelPanel.Rename("Tuber");
            _modelPanel.Rename("Tubercle");
            _modelPanel.Recolour("#2ec4f1");
            Check("undo: the button says what it would take back", _modelPanel.CanUndo && _modelPanel.UndoWhat == "recolouring Tubercle" && !_modelPanel.CanRedo
                && MenuLine(MenuModel, BarUndo) is { Disabled: false } undoLine && undoLine.Tip.Contains("recolouring Tubercle") && MenuLine(MenuModel, BarRedo) is { Disabled: true });
            _modelPanel.Undo();
            Check("undo: a change of colour is taken back, in the saved file too", Now(extraId).Colour == firstColour && Saved().Annotations.Last().Colour == firstColour && Now(extraId).Name == "Tubercle");
            _modelPanel.Undo();
            Check("undo: a name typed letter by letter is taken back in one step", Now(extraId).Name == firstName && Saved().Annotations.Last().Name == firstName);
            _modelPanel.Undo();
            Check("undo: taking back the adding of a feature removes it", Saved().Annotations.Count == countBeforeUndo && _modelPanel.AllAnnotations().All(a => a.Id != extraId) && _modelPanel.SelectedId != extraId);
            _modelPanel.Redo();
            _modelPanel.Redo();
            _modelPanel.Redo();
            Check("redo: the three steps are put back in order, and then there is nothing more to put back",
                Saved().Annotations.Count == countBeforeUndo + 1 && Now(extraId).Name == "Tubercle" && Now(extraId).Colour == "#2ec4f1" && !_modelPanel.CanRedo);
            await Frames(2);
            await Snapshot("undo-1-buttons");
            _modelPanel.Select(extraId);
            _modelPanel.DeleteSelected();
            bool wasDeleted = Saved().Annotations.Count == countBeforeUndo;
            _modelPanel.Undo();
            Check("undo: a deleted feature comes back as it was", wasDeleted && Saved().Annotations.Count == countBeforeUndo + 1 && Now(extraId).Name == "Tubercle");
            string basisBefore = Saved().SideBasis;
            _modelPanel.SetSideBasis(SideBasis.Confirmed);
            bool basisChanged = Saved().SideBasis == SideBasis.Confirmed;
            _modelPanel.Undo();
            Check("undo: changes on the set-up page are taken back too", basisChanged && Saved().SideBasis == basisBefore);

            _modelPanel.ResumePainting(brushed.Id);
            double beforeStroke = PaintedArea();
            for (float degrees = -24f; degrees <= 24f; degrees += 4f) OnBrush(Screen(degrees, 8f), false);
            _modelPanel.StrokeEnded();
            double withStroke = PaintedArea();
            _modelPanel.Undo();
            Check($"undo: with the brush in hand, the last stroke is taken back and the brush stays in hand ({beforeStroke:0} mm², {withStroke:0} with the stroke)",
                withStroke > beforeStroke + 50 && System.Math.Abs(PaintedArea() - beforeStroke) < 0.01 && _modelPanel.IsPainting
                && _modelPanel.LivePaint!.Count == Measure.FromRuns(Now(brushed.Id).Painted, _surface!.PointCount).Count);
            _modelPanel.Redo();
            Check("redo: the stroke is put back", System.Math.Abs(PaintedArea() - withStroke) < 0.01 && _modelPanel.LivePaint!.Count == Measure.FromRuns(Now(brushed.Id).Painted, _surface.PointCount).Count);
            _modelPanel.StopPainting();

            // ---- Placing a feature again: it moves, and keeps its name, note, colour and the place of its name.
            _modelPanel.SetLabel(point.Id, V(Now(point.Id).Start) * 1.3f + new Vector3(4f, 0f, 0f));
            Vector3 oldStart = V(Now(point.Id).Start), oldLabel = V(Now(point.Id).Label);
            string oldName = Now(point.Id).Name, oldColour = Now(point.Id).Colour;
            int countBeforePlacing = Saved().Annotations.Count;
            _modelPanel.PlaceAgain(point.Id);
            Check("place again: picking starts as when the feature was added, and it stays where it is meanwhile",
                _modelPanel.IsPlacingAgain && _modelPanel.IsPicking && V(Now(point.Id).Start).DistanceTo(oldStart) < 1e-6f && _modelPanel.PromptText.StartsWith("Placing "));
            await Frames(2);
            await Snapshot("place-again-1-picking");
            TryPickSurface(Screen(40f, -30f), out Vector3 newSpot, out _);
            OnTap(Screen(40f, -30f));
            Annotation moved = Now(point.Id);
            Check("place again: a point moves to the spot picked and keeps its name and colour; nothing is added",
                !_modelPanel.IsPicking && V(moved.Start).DistanceTo(newSpot) < 1e-3f && newSpot.DistanceTo(oldStart) > 10f && moved.Name == oldName && moved.Colour == oldColour
                && Saved().Annotations.Count == countBeforePlacing && V(Saved().Annotations.First(a => a.Id == point.Id).Start).DistanceTo(newSpot) < 1e-3f);
            Check("place again: its name moves with it", (V(moved.Label) - oldLabel).DistanceTo(newSpot - oldStart) < 1e-3f);
            _modelPanel.Undo();
            Check("place again: it can be taken back", V(Now(point.Id).Start).DistanceTo(oldStart) < 1e-6f && V(Now(point.Id).Label).DistanceTo(oldLabel) < 1e-6f);
            _modelPanel.Redo();
            _modelPanel.PlaceAgain(point.Id);
            _modelPanel.CancelPicking();
            Check("place again: cancelling leaves the feature where it is", !_modelPanel.IsPicking && !_modelPanel.IsPlacingAgain && V(Now(point.Id).Start).DistanceTo(newSpot) < 1e-3f);

            TryPickSurface(Screen(-30f, 50f), out Vector3 areaCentre, out _);
            string areaName = Now(area.Id).Name;
            _modelPanel.PlaceAgain(area.Id);
            OnTap(Screen(-30f, 50f));
            OnTap(Screen(-20f, 50f));
            await WaitForSurface();
            Annotation relaid = Now(area.Id);
            Check($"place again: an area is picked again by its centre and a spot on its edge, measured along the surface (now reaching {relaid.Radius:0.0} mm)",
                !_modelPanel.IsPicking && relaid.Name == areaName && V(relaid.Start).DistanceTo(areaCentre) < 2f && relaid.Radius > 2.0 && relaid.Radius < 6.0
                && Saved().Annotations.Count(a => a.Kind == AnnotationKind.Area) == 1);
            _modelPanel.PlaceAgain(distance.Id);
            OnTap(Screen(-10f, -40f));
            OnTap(Screen(10f, -40f));
            Check("place again: a distance is picked again point by point", _modelPanel.FinishPicking() && Now(distance.Id).Path.Count == 2 && Saved().Annotations.Count == countBeforePlacing);
            Check("place again: a painted area is offered the brush instead",
                _modelPanel.MenuFor(brushed.Id).Any(m => m.Id == ModelPanel.MenuPaint) && _modelPanel.MenuFor(brushed.Id).All(m => m.Id != ModelPanel.MenuPlaceAgain));

            // ---- A right-click anywhere on a feature opens its menu: inside its region, or on its line, not only beside its marks or on its name.
            _modelPanel.CloseMenu();
            _modelPanel.StartPicking(AnnotationKind.Area);
            OnTap(Screen(-45f, 0f));
            OnTap(Screen(-30f, 0f));
            await WaitForSurface();
            Annotation wide = _modelPanel.AllAnnotations().Last(a => a.Kind == AnnotationKind.Area);
            _modelPanel.StartPicking(AnnotationKind.Distance);
            OnTap(Screen(-40f, -55f));
            OnTap(Screen(40f, -55f));
            _modelPanel.FinishPicking();
            Annotation longStep = _modelPanel.AllAnnotations().Last(a => a.Kind == AnnotationKind.Distance);
            _modelPanel.Select("");
            await Frames(2);
            Vector2 inArea = Screen(-38f, 6f), inPolygon = Screen(0f, 8f), inPaint = Screen(16f, -16f), bare = Screen(55f, 40f);
            Vector2 onStep = _rig.Camera.UnprojectPosition(_subject!.GlobalTransform * ((V(longStep.Path[0]) + V(longStep.Path[1])) * 0.5f));
            Check("region: inside an area, away from its centre mark, the pointer is on that area",
                _annotationLayer.FeatureNear(inArea, _rig.Camera) == "" && FeatureAt(inArea) == wide.Id);
            // Earlier tests left paint inside the polygon too. Where regions overlap the smaller is found; with the paint hidden, the polygon.
            string underBoth = FeatureAt(inPolygon);
            _modelPanel.SetShownFor(brushed.Id, false);
            await Frames(2);
            Check("region: inside a polygon the pointer is on that polygon, and on paint lying in it when that is the smaller",
                _annotationLayer.FeatureNear(inPolygon, _rig.Camera) == "" && FeatureAt(inPolygon) == polygon.Id && (underBoth == polygon.Id || underBoth == brushed.Id));
            OnRightTap(inPolygon);
            Check("region: a right-click inside a polygon opens the polygon's menu", _modelPanel.MenuIsOpen && _modelPanel.SelectedId == polygon.Id);
            _modelPanel.CloseMenu();
            {
                // The same with a real right button, pressed and let go through the window.
                _modelPanel.Select("");
                GetViewport().PushInput(new InputEventMouseMotion { Position = inPolygon, GlobalPosition = inPolygon }, inLocalCoords: true);
                GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true, Position = inPolygon, GlobalPosition = inPolygon, ButtonMask = MouseButtonMask.Right }, inLocalCoords: true);
                GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = false, Position = inPolygon, GlobalPosition = inPolygon }, inLocalCoords: true);
                await Frames(2);
                // A menu opened by a pushed click does not stay open in a test run, so what is checked is that the click reached
                // the polygon: opening a feature's menu chooses that feature. The menu itself is checked by the call above.
                Check("region: a real right-click inside a polygon reaches that polygon", _modelPanel.SelectedId == polygon.Id);
                _modelPanel.CloseMenu();
            }
            _modelPanel.SetShownFor(brushed.Id, true);
            _modelPanel.Select("");
            await Frames(2);
            Check("region: on paint the pointer is on that painted area",
                _annotationLayer.FeatureNear(inPaint, _rig.Camera) == "" && FeatureAt(inPaint) == brushed.Id);
            Check("region: on a distance's line, far from both its ends, the pointer is on that distance",
                onStep.DistanceTo(_rig.Camera.UnprojectPosition(_subject.GlobalTransform * V(longStep.Path[0]))) > 40f && FeatureAt(onStep) == longStep.Id
                && FeatureAt(onStep + new Vector2(0f, AnnotationLayer.OnLineWithin + 9f)) != longStep.Id);
            Check("region: bare bone belongs to no feature", FeatureAt(bare) == "");
            OnRightTap(inArea);
            await Frames(2);
            Check("region: a right-click inside an area opens that area's menu, with changing its place on it",
                _modelPanel.MenuIsOpen && _modelPanel.SelectedId == wide.Id && _modelPanel.MenuFor(wide.Id).Any(m => m.Id == ModelPanel.MenuPlaceAgain && m.Text == ModelPanel.MenuPlaceAgainText));
            await Snapshot("region-1-right-click-inside-an-area");
            _modelPanel.CloseMenu();
            OnRightTap(inPaint);
            Check("region: a right-click on paint opens the painted area's menu, with changing it by the brush on it",
                _modelPanel.MenuIsOpen && _modelPanel.SelectedId == brushed.Id && _modelPanel.MenuFor(brushed.Id).Any(m => m.Id == ModelPanel.MenuPaint && m.Text == ModelPanel.MenuPaintText));
            _modelPanel.CloseMenu();
            // A small feature inside a large one can still be reached: the smaller region wins, unless the larger is the one chosen in the list.
            _modelPanel.StartPicking(AnnotationKind.Area);
            OnTap(Screen(-42f, 2f));
            OnTap(Screen(-34f, 2f));
            await WaitForSurface();
            Annotation small = _modelPanel.AllAnnotations().Last(a => a.Kind == AnnotationKind.Area);
            _modelPanel.Select("");
            await Frames(2);
            Vector2 inBoth = Screen(-39f, 5f);
            // Asked of the regions themselves, since a spot this near a small area's centre mark can also be "beside the mark" in a small window.
            TryPickSurface(inBoth, out Vector3 bothSpot, out _);
            int bothPoint = _surface!.NearestPoint(bothSpot.X, bothSpot.Y, bothSpot.Z);
            string nearBoth = _annotationLayer.FeatureNear(inBoth, _rig.Camera);
            Check($"region: where a small area lies inside a large one, the small one is found (beside a mark there: '{nearBoth}')",
                small.Id != wide.Id && _annotationLayer.FeatureUnder(inBoth, _rig.Camera, bothPoint) == small.Id && (nearBoth == "" || nearBoth == small.Id) && FeatureAt(inBoth) == small.Id);
            Check("region: unless the large one is the feature chosen in the list", _annotationLayer.FeatureUnder(inBoth, _rig.Camera, bothPoint, wide.Id) == wide.Id);
            _modelPanel.Select(small.Id);
            _modelPanel.DeleteSelected();

            // Changing a feature's place from its menu works as adding it did, and the model view says what is being waited for.
            Vector3 wideStart = V(Now(wide.Id).Start);
            _modelPanel.MenuAction(wide.Id, ModelPanel.MenuPlaceAgain);
            await Frames(2);
            Check("change place: from the menu, picking starts as when the feature was added, and the model view says what to do",
                _modelPanel.IsPlacingAgain && _toolHint.Visible && _toolHintText.Text.StartsWith("Placing ") && _toolHintText.Text.Contains("Click the centre of the area") && _toolHintText.Text.EndsWith("Escape cancels."));
            Check("change place: while a place is being picked, a click inside a region is part of the picking, not a menu", FeatureAt(inPolygon) == "");
            await Snapshot("change-place-1-hint-on-the-model-view");
            OnTap(Screen(-50f, 20f));
            Check("change place: the hint follows each step", _toolHintText.Text.Contains("Now click a spot on its edge"));
            OnTap(Screen(-40f, 20f));
            await WaitForSurface();
            await Frames(2);
            Check("change place: the area is where it was picked the second time, and the hint is gone",
                !_modelPanel.IsPicking && !_toolHint.Visible && V(Now(wide.Id).Start).DistanceTo(wideStart) > 5f && Saved().Annotations.Count(a => a.Id == wide.Id) == 1);
            _modelPanel.MenuAction(brushed.Id, ModelPanel.MenuPaint);
            await Frames(2);
            Check("change place: a painted area takes the brush up again, and the model view says so", _modelPanel.IsPainting && _modelPanel.PaintingId == brushed.Id && _toolHint.Visible);
            _modelPanel.StopPainting();
            await Frames(2);
            Check("change place: putting the brush down takes the hint away", !_toolHint.Visible);
            foreach (string made in new[] { wide.Id, longStep.Id })
            {
                _modelPanel.Select(made);
                _modelPanel.DeleteSelected();
            }

            // ---- The display: menus, projection, surface, light, background, full screen.
            Check("features: the kinds to add are on the Mark and Measure menus (+ on each part opens its menu); the parts hold no buttons to add a kind",
                MenuLineWords(MenuMark).Contains("Point") && MenuLineWords(MenuMeasure).Contains("Distance")
                && !Descendants(_modelPanel.MeasuresPage).Concat(Descendants(_modelPanel.MarksPage)).OfType<Button>().Any(b => b.Text.StartsWith("+ ")));
            Check("display: the bar across the top has Scans, Bookmarks, Display and Help (M13); the model's menu and its sub-menus have no title anywhere; there is no menu bar above the bone list and no menu button on the view",
                Enumerable.Range(0, _bar.MenuCount).Count(m => !_bar.IsPopup(m)) == 4 && Enumerable.Range(0, 4).Select(i => _bar.TitleOf(i)).SequenceEqual(new[] { "Scans", "Bookmarks", "Display", "Help" })
                && Enumerable.Range(0, 4).All(_bar.IsOnBar) && new[] { MenuModel, MenuMark, MenuMeasure, MenuView, MenuThisScan }.All(_bar.IsPopup)
                && FindChildren("*", "MenuBar", true, false).Count == 0 && FindChildren("ViewMenuButton", "", true, false).Count == 0 && !_leftDock.IsAncestorOf(_bar));
            Check("display: the older Display menus are one set, kept for the right edge's Slice row",
                _displayMenus.Count == 1 && _displayMenus.All(d => d.Menu.ItemCount == 18 && d.ColourMap.ItemCount == 7 && d.Section.ItemCount >= 12 && d.SectionMove.ItemCount == 7 && d.Projection.ItemCount == 2 && d.Surface.ItemCount == 3 && d.Relief.ItemCount == 5 && d.Light.ItemCount == 3 && d.Background.ItemCount == 4));
            OpenModelMenu(new Vector2(700f, 300f));
            Check("display: the model's menu has no Display line: how the scan is drawn is on the right edge (M13)", _bar.OpenMenu == MenuModel && !_bar.LinesOf(MenuModel).Any(l => l.Text.StartsWith("Display")));
            _bar.Close();

            // ---- M12, stage B1: the look and the bar across the top.
            await BarSelfTest(Check);
            // ---- M12, stage B2: the left edge.
            await LeftEdgeSelfTest(Check);
            await StudySelfTest(Check);
            // ---- M12, stage B3: the right edge.
            await RightEdgeSelfTest(Check);
            // ---- Stage 5 of the study mode: the landmark checklist (L-05).
            await ChecklistSelfTest(Check);
            // ---- Stage 10 of the study mode: the Facts part of the right edge (S7-facts, S7-bone).
            await FactsSelfTest(Check);
            // ---- Stage 7 of the study mode, its first part: Rock, Cover the names, Study settings' four lines more (S4).
            await LearnViewerSelfTest(Check);
            // ---- M12, stage B4: measurements.
            await MeasurementsSelfTest(Check);

            Vector3 beside = _rig.Pivot + _rig.ViewBasis.X * 12f + _rig.ViewBasis.Y * 7f;
            Vector2 besideBefore = _rig.Camera.UnprojectPosition(beside);
            _rulers.WorkOutScale(out _);
            double scaleBefore = _rulers.UnitsPerPixel;
            bool trueEverywhereBefore = _rulers.TrueEverywhere;
            MenuChosen(DisplayParallel);
            await Frames(2);
            _rulers.WorkOutScale(out _);
            Check("display: the parallel view keeps the framing, and the scale is then true over the whole view",
                _rig.Parallel && _rig.Camera.Projection == Camera3D.ProjectionType.Orthogonal && _rig.Camera.UnprojectPosition(beside).DistanceTo(besideBefore) < 1.5f
                && !trueEverywhereBefore && _rulers.TrueEverywhere && System.Math.Abs(_rulers.UnitsPerPixel / scaleBefore - 1.0) < 0.002);
            Vector3 nearSide = _rig.Pivot + _rig.ViewBasis.Z * 25f + _rig.ViewBasis.X * 10f, farSide = _rig.Pivot - _rig.ViewBasis.Z * 25f + _rig.ViewBasis.X * 10f;
            Check("display: in the parallel view a thing is the same size near and far",
                _rig.Camera.UnprojectPosition(nearSide).DistanceTo(_rig.Camera.UnprojectPosition(farSide)) < 0.5f);
            Check("display: picking on the model still lands where the pointer is",
                TryPickSurface(Screen(20f, 10f), out Vector3 pickedParallel, out _) && _rig.Camera.UnprojectPosition(_subject.GlobalTransform * pickedParallel).DistanceTo(Screen(20f, 10f)) < 2f
                && FeatureAt(inPaint) == brushed.Id);
            Check("display: On now, in the right edge, says what is not as it started, and the Display part's Projection row shows it", StateLineNow().SequenceEqual(new[] { "Parallel view" })
                && OnNowRows().SequenceEqual(new[] { "Parallel view" }) && _projectionChoice.On == 1 && !_onNowEmpty.IsVisibleInTree());
            await Snapshot("display-1-parallel");
            _rig.ZoomBy(0.25f);
            await ViewSettled();
            await Frames(2);
            Check("display: zooming far in on a parallel view does not cut into the model",
                TryPickSurface(GetViewport().GetVisibleRect().Size * 0.5f, out Vector3 closeUp, out _) && closeUp.Length() > 29f);
            await Snapshot("display-1b-parallel-close");
            _rig.ResetView(snap: true);
            await Frames(2);
            _UnhandledKeyInput(new InputEventKey { Keycode = Key.O, Pressed = true });
            Check("display: the O key goes between parallel and perspective", !_rig.Parallel && _rig.Camera.Projection == Camera3D.ProjectionType.Perspective && StateLineNow().Count == 0 && OnNowRows().Count == 0 && _projectionChoice.On == 0);

            Material? asScanned = _meshes[0].MaterialOverride;
            MenuChosen(DisplayPlain);
            Check("display: plain bone draws every part in one plain tone", _surfaceMode == SurfaceMode.PlainBone && _meshes.All(m => m.MaterialOverride is StandardMaterial3D { AlbedoTexture: null, VertexColorUseAsAlbedo: false }));
            MenuChosen(DisplaySeeThrough);
            await Frames(3);
            Check("display: see-through draws the bone as a shell, and features stay as they were",
                _meshes.All(m => m.MaterialOverride is ShaderMaterial) && _annotationLayer.GetChildCount() > 0 && StateLineNow().SequenceEqual(new[] { "See-through" }));
            await Snapshot("display-2-see-through");
            MenuChosen(DisplayWhite);
            await Frames(3);
            Check("display: the background can be white", _backdrop == Backdrop.White && _grid.Background == new Color(1f, 1f, 1f) && StateLineNow().SequenceEqual(new[] { "See-through", "White background" }));
            await Snapshot("display-3-see-through-on-white");
            PutBack("See-through");
            Check("display: a word on the state line puts that one thing back", _surfaceMode == SurfaceMode.AsScanned && _meshes[0].MaterialOverride == asScanned && StateLineNow().SequenceEqual(new[] { "White background" }));
            MenuChosen(DisplayPlain);
            MenuChosen(DisplayRaking);
            await Frames(3);
            Check("display: a raking light comes low across the surface, and the light ball follows", _lightDirection.DistanceTo(RakingLight) < 1e-4f && _lightBall.Direction.DistanceTo(RakingLight) < 1e-4f);
            await Snapshot("display-4-plain-raking-on-white");
            MenuChosen(DisplayHeadlight);
            Check("display: a headlight comes from the viewer", _lightDirection.DistanceTo(new Vector3(0f, 0f, 1f)) < 1e-4f);
            MenuChosen(DisplayLightStart);
            _rig.OrbitBy(new Vector2(160f, 40f));
            _rig.ZoomBy(0.5f);
            await ViewSettled();
            Quaternion turnedFor = _rig.Orientation;
            MenuChosen(DisplayFit);
            await ViewSettled();
            Check("display: fitting the scan brings it all into view, turned as it was", _rig.Orientation.AngleTo(turnedFor) < 1e-3f && Mathf.Abs(_rig.Distance / _rig.Camera.GlobalPosition.DistanceTo(_rig.Pivot) - 1f) < 0.01f
                && _rig.Camera.IsPositionInFrustum(_subject.GlobalTransform * new Vector3(0f, 29f, 0f)) && _rig.Camera.IsPositionInFrustum(_subject.GlobalTransform * new Vector3(0f, -29f, 0f)));
            bool leftFolded = _leftDock.Collapsed, rightFolded = _rightDock.Collapsed;
            _UnhandledKeyInput(new InputEventKey { Keycode = Key.F11, Pressed = true });
            await Frames(3);
            Check("display: full screen folds both side sections away and keeps the bar", _fullScreen && _leftDock.Collapsed && _rightDock.Collapsed && _bar.IsVisibleInTree());
            await Snapshot("display-5-full-screen");
            _UnhandledKeyInput(new InputEventKey { Keycode = Key.Escape, Pressed = true });
            await Frames(2);
            Check("display: Escape comes back from full screen with the sections as they were", !_fullScreen && _leftDock.Collapsed == leftFolded && _rightDock.Collapsed == rightFolded);

            MenuChosen(DisplayReset);
            Check("display: putting the display back gives perspective, the scan's own surface and the dark background",
                !_rig.Parallel && _surfaceMode == SurfaceMode.AsScanned && _backdrop == Backdrop.Dark && _meshes[0].MaterialOverride == asScanned && StateLineNow().Count == 0);

            // ---- The display, second part: triangles, inside faces, relief, edge shading, the scale bar, turning about a point.
            _rig.ResetView(snap: true);
            await Frames(2);
            int MarkedParts(Node under) => (under.HasMeta(DrawnAidMark) ? 1 : 0) + under.GetChildren().Sum(MarkedParts);
            MenuChosen(DisplayTriangles);
            await Frames(3);
            Check("display: triangles are drawn over the scan as a part of their own, sharing its surface, and the scan itself is as it was",
                _triangles && AidsDrawn(TrianglesName) == _meshes.Count && _meshes.All(m => m.GetNode<MeshInstance3D>(TrianglesName).Mesh == m.Mesh && m.GetNode<MeshInstance3D>(TrianglesName).MaterialOverride is ShaderMaterial)
                && _meshes[0].MaterialOverride == asScanned && StateLineNow().SequenceEqual(new[] { "Triangles" }));
            Check("display: the triangles cannot be clicked: a pick still lands on the scan", TryPick(Screen(20f, 10f), out _, out MeshInstance3D? pickedUnderLines) && _meshes.Contains(pickedUnderLines!));
            _rig.ZoomBy(0.3f);
            await ViewSettled();
            await Snapshot("display-6-triangles");
            MenuChosen(DisplaySeeThrough);
            await Frames(3);
            await Snapshot("display-6b-triangles-see-through");
            MenuChosen(DisplayAsScanned);
            _rig.ResetView(snap: true);
            _UnhandledKeyInput(new InputEventKey { Keycode = Key.W, Pressed = true });
            await Frames(2);
            Check("display: the W key takes the triangles away again, leaving nothing behind", !_triangles && AidsDrawn(TrianglesName) == 0 && MarkedParts(_subject) == 0 && StateLineNow().Count == 0);

            MenuChosen(DisplayInside);
            await Frames(2);
            Check("display: inside faces are tinted by a part of their own", _insideTint && AidsDrawn(InsideName) == _meshes.Count && StateLineNow().SequenceEqual(new[] { "Inside faces tinted" }));
            // From inside the test ball, every face seen is an inside face.
            Quaternion turnedBefore = _rig.Orientation;
            float distanceBefore = _rig.Distance;
            _rig.GoTo(turnedBefore, 8f, Vector3.Zero, snap: true);
            await Frames(3);
            await Snapshot("display-7-inside-faces-from-inside");
            _rig.ResetView(snap: true);
            MenuChosen(DisplaySeeThrough);
            Check("display: a see-through shell shows both faces already, so the tint is left off it", _insideTint && AidsDrawn(InsideName) == 0);
            MenuChosen(DisplayAsScanned);
            Check("display: the tint comes back with a solid surface", AidsDrawn(InsideName) == _meshes.Count);
            PutBack("Inside faces tinted");
            Check("display: its word on the state line takes the tint away", !_insideTint && AidsDrawn(InsideName) == 0 && MarkedParts(_subject) == 0);

            MenuChosen(DisplayPlain);
            MenuChosen(DisplayReliefOff);
            await Frames(3);
            Check("display: relief off leaves the light alone to shape the bone", _relief == Relief.Off && !_environment.SsaoEnabled && StateLineNow().SequenceEqual(new[] { "Plain bone", "Relief off" }));
            await Snapshot("display-8-relief-off");
            MenuChosen(DisplayReliefStrong);
            MenuChosen(DisplayEdges);
            await Frames(3);
            Check("display: strong relief darkens hollows under the main light too, and edge shading is a layer over the whole view",
                _relief == Relief.Strong && _environment.SsaoEnabled && _environment.SsaoIntensity > 2f && _environment.SsaoLightAffect > 0f
                && _edgeShading && _edgeQuad != null && _edgeQuad.Visible && StateLineNow().SequenceEqual(new[] { "Plain bone", "Strong relief", "Edge shading" }));
            await Snapshot("display-9-strong-relief-and-edges");
            MenuChosen(DisplayEdges);
            MenuChosen(DisplayReliefSoft);
            Check("display: soft relief is how the app starts", _relief == Relief.Soft && _environment.SsaoEnabled && _environment.SsaoLightAffect > 0f && _environment.SsaoLightAffect < 1f && !_edgeQuad!.Visible);
            MenuChosen(DisplayAsScanned);

            MenuChosen(DisplayScaleBar);
            await Frames(3);
            bool barWorked = _scaleBar.WorkOut();
            double barLead = _scaleBar.ShownLength / System.Math.Pow(10, System.Math.Floor(System.Math.Log10(_scaleBar.ShownLength) + 1e-9));
            Check($"display: the scale bar is a round length that fits, true to the rulers ({_scaleBar.Words})",
                _scaleBarShown && _scaleBar.IsVisibleInTree() && barWorked && _scaleBar.Pixels is > 70f and <= 200.5f
                && new[] { 1.0, 2.0, 5.0 }.Any(l => System.Math.Abs(barLead - l) < 1e-6) && System.Math.Abs(_scaleBar.Pixels * _rulers.UnitsPerPixel - _scaleBar.Length) < _scaleBar.Length * 0.002
                && _scaleBar.Words.EndsWith("at the centre of the view") && StateLineNow().Count == 0);
            await Snapshot("display-10-scale-bar");
            // Its length on the model: two spots that far apart across the view are that far apart on the screen.
            Vector3 barFrom = _rig.Pivot, barTo = _rig.Pivot + _rig.ViewBasis.X * (float)_scaleBar.Length;
            Check("display: a length of the bar's size at the centre of the view is as long on the screen as the bar",
                Mathf.Abs(_rig.Camera.UnprojectPosition(barFrom).DistanceTo(_rig.Camera.UnprojectPosition(barTo)) - _scaleBar.Pixels) < 1.5f);
            SetUnits(LengthUnit.Inches);
            await Frames(2);
            _scaleBar.WorkOut();
            Check($"display: in inches the bar is a round number of inches ({_scaleBar.Words})", _scaleBar.Words.Contains(" in") && System.Math.Abs(_scaleBar.Length / _scaleBar.ShownLength - 25.4) < 1e-6);
            SetUnits(LengthUnit.Millimetres);
            MenuChosen(DisplayParallel);
            await Frames(2);
            _scaleBar.WorkOut();
            Check("display: in the parallel view the bar holds everywhere and says nothing about the centre", !_scaleBar.Words.Contains("centre"));
            MenuChosen(DisplayPerspective);

            // Turning about a point: a right-click on bareBone bone offers it first.
            Vector2 bareBone = Vector2.Zero;
            foreach ((float right, float up) in new[] { (-35f, -30f), (-40f, 20f), (35f, -35f), (0f, -40f), (-20f, 40f) })
            {
                Vector2 at = Screen(right, up);
                if (FeatureAt(at).Length == 0 && TryPick(at, out _, out _)) { bareBone = at; break; }
            }
            TryPick(bareBone, out Vector3 spotOnBone, out _);
            Check("display: the middle of the scan is what the view turns about to begin with", bareBone != Vector2.Zero && _rig.TurnsAboutTheMiddle);
            OnRightTap(bareBone);
            await Frames(2);
            Check("display: a right-click on the bare bone opens the model's menu, with turning about that spot first under This spot",
                _bar.OpenMenu == MenuModel && _bar.LinesOf(MenuModel).Where(l => l.Kind != LineKind.Heading).Select(l => l.Id).FirstOrDefault() == BarTurnHere && _menuPoint != null);
            await Snapshot("display-11-right-click-on-bone");
            _bar.Close();
            BarChosen(BarTurnHere);
            await ViewSettled();
            Check("display: the spot comes to the middle of the view and the model turns about it",
                _rig.Pivot.DistanceTo(spotOnBone) < 0.05f && !_rig.TurnsAboutTheMiddle && _rig.Camera.UnprojectPosition(spotOnBone).DistanceTo(_rig.Camera.UnprojectPosition(_rig.Pivot)) < 1f);
            Vector2 spotBefore = _rig.Camera.UnprojectPosition(spotOnBone);
            _rig.OrbitBy(new Vector2(120f, 30f));
            await Frames(2);
            Check("display: turned, the spot stays where it is in the view", _rig.Camera.UnprojectPosition(spotOnBone).DistanceTo(spotBefore) < 1.5f);
            OpenModelMenu(new Vector2(700f, 300f));
            _bar.OpenSubOf(MenuModel, BarSubView);
            Check("display: afterwards, off the bone, the model's menu has no spot lines, and View › Centre the scan (F) goes back to the middle", _bar.OpenSubMenu == MenuView
                && !_bar.LinesOf(MenuModel).Any(l => l.Id == BarTurnHere) && _bar.LinesOf(MenuView).Single(l => l.Id == BarCentre) is { Disabled: false, Key: "F" });
            _bar.Close();
            BarChosen(BarCentre);
            await ViewSettled();
            Check("display: and that keeps the zoom and the turn", _rig.TurnsAboutTheMiddle && _rig.Pivot.Length() < 0.05f);
            OpenModelMenu(new Vector2(700f, 300f));
            Check("display: with nothing to offer about a spot, the model's menu starts with Mark", _bar.LinesOf(MenuModel).First(l => l.Kind != LineKind.Heading).Id == BarSubMark);
            _bar.Close();

            // ---- Turning: the model turns about its own middle in the centre of the screen and stays put (R-01, D-169).
            Vector2 screenMiddle = _rig.Camera.UnprojectPosition(_rig.ViewCentre);
            Vector2 MiddleOnScreen() => _rig.Camera.UnprojectPosition(_rig.Pivot);
            Vector2 bonePress = Screen(15f, 10f);
            // Quick strokes of turning by hand: the second press counts as a double-click, as the system marks it.
            _input._UnhandledInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = bonePress, ButtonMask = MouseButtonMask.Left });
            _input._UnhandledInput(new InputEventMouseMotion { Position = bonePress + new Vector2(30f, 0f), Relative = new Vector2(30f, 0f), ButtonMask = MouseButtonMask.Left });
            _input._UnhandledInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = bonePress + new Vector2(30f, 0f) });
            _input._UnhandledInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, DoubleClick = true, Position = bonePress, ButtonMask = MouseButtonMask.Left });
            _input._UnhandledInput(new InputEventMouseMotion { Position = bonePress + new Vector2(0f, 25f), Relative = new Vector2(0f, 25f), ButtonMask = MouseButtonMask.Left });
            _input._UnhandledInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = bonePress + new Vector2(0f, 25f) });
            await ViewSettled();
            Check($"turning: quick strokes by hand, the second a double-click on the bone, turn the model and leave it where it was: about its middle, in the centre of the screen ({MiddleOnScreen().DistanceTo(screenMiddle):0.00} px off)",
                _rig.TurnsAboutTheMiddle && _rig.IsCentred && MiddleOnScreen().DistanceTo(screenMiddle) < 0.5f);
            OnDoubleTap(Screen(-10f, 5f));
            await ViewSettled();
            Check("turning: a double-click on the bone does nothing to the view", _rig.TurnsAboutTheMiddle && MiddleOnScreen().DistanceTo(screenMiddle) < 0.5f);
            _rig.RollBy(0.4f);
            _rig.TurnBy(0.5f, -0.3f, 0.2f);
            await ViewSettled();
            Check("turning: rolling and the turn buttons keep the middle on its pixel too", MiddleOnScreen().DistanceTo(screenMiddle) < 0.5f);
            _rig.PanBy(new Vector2(60f, -35f));
            await Frames(2);
            Vector2 slidTo = MiddleOnScreen();
            _rig.OrbitBy(new Vector2(80f, 40f));
            _rig.RollBy(0.3f);
            await Frames(2);
            Check($"turning: slid off centre, the bone turns in place where it now sits (the middle {MiddleOnScreen().DistanceTo(slidTo):0.00} px from where it was slid to), and the turning point is unchanged",
                slidTo.DistanceTo(screenMiddle + new Vector2(60f, -35f)) < 1f && MiddleOnScreen().DistanceTo(slidTo) < 0.5f && _rig.TurnsAboutTheMiddle && !_rig.IsCentred);
            float zoomBefore = _rig.Distance;
            _rig.ZoomBy(0.7f);
            await ViewSettled();
            Check("turning: zooming keeps the slid bone where it sits on the screen", MiddleOnScreen().DistanceTo(slidTo) < 1f && _rig.Distance < zoomBefore);
            _input._UnhandledInput(new InputEventKey { Keycode = Key.F, Pressed = true });
            await ViewSettled();
            Check($"turning: F centres the scan: its middle back in the centre of the screen, the zoom and the turn kept ({_rig.IsCentred}, {_rig.TurnsAboutTheMiddle}, {MiddleOnScreen().DistanceTo(screenMiddle):0.00} px, {_rig.Distance / zoomBefore:0.000} of the distance)", _rig.IsCentred && _rig.TurnsAboutTheMiddle && MiddleOnScreen().DistanceTo(screenMiddle) < 0.5f && Mathf.Abs(_rig.Distance - zoomBefore * 0.7f) < zoomBefore * 0.01f);
            Annotation? facing = _modelPanel.AllAnnotations().FirstOrDefault(a => a.Kind == AnnotationKind.Point && a.Normal is { Length: 3 });
            if (facing != null)
            {
                _modelPanel.Select(facing.Id, focus: true);
                await ViewSettled();
                Vector3 outward = (_subject!.GlobalTransform.Basis * V(facing.Normal)).Normalized();
                Check($"turning: going to a feature turns the model so the feature faces you ({outward.Dot(_rig.Camera.GlobalBasis.Z):0.000}); the middle stays in the centre and the turning point is the same",
                    outward.Dot(_rig.Camera.GlobalBasis.Z) > 0.995f && _rig.TurnsAboutTheMiddle && MiddleOnScreen().DistanceTo(screenMiddle) < 0.5f);
                _modelPanel.MenuAction(facing.Id, ModelPanel.MenuTurnAbout);
                await ViewSettled();
                Vector3 featureInWorld = _subject.GlobalTransform * V(facing.Start);
                Check("turning: \"Turn about this feature\" on its menu brings it to the centre and turns about it, named on the line at the foot, with a mark on the view",
                    _rig.Pivot.DistanceTo(featureInWorld) < 0.05f && !_rig.TurnsAboutTheMiddle && StateLineNow().Contains("Turning about a chosen point")
                    && _turningMark.Visible && _turningMark.At.DistanceTo(_rig.Camera.UnprojectPosition(featureInWorld)) < 1f);
                await Snapshot("turning-1-chosen-point");
                PutBack("Turning about a chosen point");
                await ViewSettled();
                Check("turning: its word on the line at the foot centres the scan again, and the mark goes", _rig.TurnsAboutTheMiddle && _rig.IsCentred && !_turningMark.Visible && !StateLineNow().Contains("Turning about a chosen point"));
            }

            // ---- Spin in any direction (R-02, D-171).
            _rig.ResetView(snap: true);
            await Frames(2);
            Check("spin: as the app starts it turns right to left, as it always did, and its tooltip says where to choose the direction",
                _spinWay == SpinWay.Across && _spinAngle == 180f && SpinWords() == "right to left" && _spinButton.TooltipText.Contains("The buttons under it choose the way") && _spinButton.TooltipText.Contains("right-click"));
            Vector2 spinMiddle = _rig.Camera.UnprojectPosition(_rig.Pivot);
            async Task<Vector2> FrontMoves(Vector2 from)
            {
                TryPickSurface(from, out _, out _);
                TryPick(from, out Vector3 onFront, out _);
                Vector2 before = _rig.Camera.UnprojectPosition(onFront);
                SpinStep(_spinTurnSeconds / 200.0);
                await Frames(1);
                return (_rig.Camera.UnprojectPosition(onFront) - before).Normalized();
            }
            async Task<bool> FullTurnComesBack()
            {
                Basis start = _rig.Camera.GlobalBasis;
                for (int i = 0; i < 100; i++) SpinStep(_spinTurnSeconds / 100.0);
                await Frames(2);
                Basis end = _rig.Camera.GlobalBasis;
                return end.X.Dot(start.X) > 0.9999f && end.Y.Dot(start.Y) > 0.9999f && _rig.Camera.UnprojectPosition(_rig.Pivot).DistanceTo(spinMiddle) < 0.5f;
            }
            List<string> spinResults = new();
            foreach ((int id, float degrees) in new[] { (SpinLeftToRight, 0f), (SpinTopToBottom, 90f), (SpinDiagonalDown, 45f), (SpinRightToLeft, 180f), (SpinBottomToTop, 270f), (SpinDiagonalUp, 315f) })
            {
                SpinChosen(id);
                _rig.ResetView(snap: true);
                await Frames(2);
                Vector2 frontWent = await FrontMoves(spinMiddle);
                Vector2 spinWanted = new(Mathf.Cos(Mathf.DegToRad(degrees)), Mathf.Sin(Mathf.DegToRad(degrees)));
                bool back = await FullTurnComesBack();
                spinResults.Add($"{SpinWords()}: {frontWent.Dot(spinWanted):0.000}{(back ? "" : " (not back)")}");
                if (frontWent.Dot(spinWanted) < 0.995f || !back) spinResults.Add("FAILED");
            }
            Check($"spin: across the screen in each direction the front of the model moves that way, a whole turn comes back to where it began, and the middle stays on its pixel ({string.Join("; ", spinResults)})",
                !spinResults.Contains("FAILED"));
            SpinChosen(SpinRollClockwise);
            _rig.ResetView(snap: true);
            await Frames(2);
            Vector2 aboveMiddle = spinMiddle + new Vector2(0f, -60f);
            Vector2 rolled = await FrontMoves(aboveMiddle);
            bool rollBack = await FullTurnComesBack();
            Check($"spin: rolling clockwise moves the top of the model to the right ({rolled.X:0.000}), about the middle, and comes back after a turn", rolled.X > 0.99f && rollBack && SpinWords() == "rolling clockwise");
            SpinChosen(SpinLongAxis);
            _rig.ResetView(snap: true);
            await Frames(2);
            Vector3 longAxis = ScanAxisInWorld(0);
            Vector3 axisSeenBefore = _rig.Camera.GlobalBasis.Inverse() * longAxis;
            Vector3 eyeBefore = _rig.Camera.GlobalBasis.Z;
            for (int i = 0; i < 25; i++) SpinStep(_spinTurnSeconds / 100.0);
            await Frames(2);
            Vector3 axisSeenAfter = _rig.Camera.GlobalBasis.Inverse() * longAxis;
            // A quarter turn about an axis lying across the line of sight swings the eye well round.
            bool turnedQuarter = Mathf.Abs(axisSeenBefore.Z) > 0.95f || _rig.Camera.GlobalBasis.Z.Dot(eyeBefore) < 0.9f;
            Check($"spin: about the scan's long axis, that axis keeps its place on the screen as the scan turns about it ({axisSeenBefore.Dot(axisSeenAfter):0.00000}), the middle staying put",
                axisSeenBefore.Dot(axisSeenAfter) > 0.9999f && _rig.Camera.UnprojectPosition(_rig.Pivot).DistanceTo(spinMiddle) < 0.5f && SpinWords() == "about the scan's long axis" && turnedQuarter);
            SpinChosen(SpinReverse);
            Check("spin: \"The other way round\" turns about the same axis the other way", _spinWay == SpinWay.ScanAxis && _spinSign == -1 && SpinWords().EndsWith("the other way round"));
            SpinChosen(SpinTopToBottom);
            ConfigFile spinKept = LayoutNow();
            Check("spin: its direction is kept with the layout", spinKept.GetValue("view", "spin_way", "").AsString() == "across" && Mathf.IsEqualApprox((float)spinKept.GetValue("view", "spin_angle", 0.0).AsDouble(), 90f));
            _spinButton.ButtonPressed = true;
            await Frames(2);
            bool namedWhileOn = StateLineNow().Contains("Spinning top to bottom");
            PutBack("Spinning top to bottom");
            await Frames(2);
            Check("spin: while on, the line at the foot of the view names it and its direction; its words stop it", namedWhileOn && !_spinButton.ButtonPressed && !StateLineNow().Any(p => p.StartsWith("Spinning")));
            OpenSpinMenu(_spinButton.GetScreenPosition());
            await Frames(1);
            Check("spin: Spin's right-click offers the directions across, rolling, about the scan's three axes, and the other way round", _spinMenu is { Visible: true } spinMenu && spinMenu.ItemCount == 16
                && spinMenu.IsItemChecked(spinMenu.GetItemIndex(SpinTopToBottom)) && spinMenu.GetItemText(spinMenu.GetItemIndex(SpinShortAxis)) == "About the scan's short axis");
            _spinMenu?.Hide();
            OpenSpinDial();
            await Frames(1);
            _spinDial!.PointAt(_spinDial.Size * 0.5f + new Vector2(40f, 40f));
            Check($"spin: the dial points Spin at any angle ({_spinAngle:0}°, {SpinWords()})", _spinDialPanel!.Visible && Mathf.IsEqualApprox(_spinAngle, 45f) && SpinWords() == "top left to bottom right" && _spinDialWords!.Text == "Spinning top left to bottom right");
            _spinDial.PointAt(_spinDial.Size * 0.5f + new Vector2(30f, -10f));
            Check($"spin: and between the named ways ({SpinWords()})", SpinWords() == "at 342°");
            _spinDialPanel.Hide();
            SpinChosen(SpinRightToLeft);
            _rig.ResetView(snap: true);
            await Frames(2);

            // ---- The display, third part: zoom to a box, and direction marks.
            _rig.ResetView(snap: true);
            await Frames(2);
            void BoxDown(Vector2 at) => _input._UnhandledInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = at, ButtonMask = MouseButtonMask.Left });
            void BoxMove(Vector2 from, Vector2 to) => _input._UnhandledInput(new InputEventMouseMotion { Position = to, Relative = to - from, ButtonMask = MouseButtonMask.Left });
            void BoxUp(Vector2 at) => _input._UnhandledInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = at });
            void BoxKey(Key code) => _UnhandledKeyInput(new InputEventKey { Keycode = code, Pressed = true });
            // Where a spot of the window would be in the model, at the depth of a given point.
            Vector3 AtDepthOf(Vector2 screen, Vector3 point) => _rig.Camera.ProjectPosition(screen, (point - _rig.Camera.GlobalPosition).Dot(-_rig.Camera.GlobalBasis.Z));

            Check("display: no box is wanted until asked, and the Display menu offers one", !_zoomBoxWanted && !_input.BoxMode && !_zoomBand.Visible
                && _displayMenus[0].Menu.GetItemIndex(DisplayZoomBox) == _displayMenus[0].Menu.GetItemIndex(DisplayFit) + 1);
            BoxKey(Key.Z);
            Check("display: the Z key asks for a box, and the view says what to do", _zoomBoxWanted && _input.BoxMode && _toolHint.Visible && _toolHintText.Text.Contains("box"));
            Vector2 boxMiddle = Screen(20f, 15f), boxSize = _viewArea.Size * 0.25f;
            Rect2 wanted = new(boxMiddle - boxSize * 0.5f, boxSize);
            TryPick(boxMiddle, out Vector3 spotInTheBox, out _);
            Vector3 leftEdge = AtDepthOf(new Vector2(wanted.Position.X, boxMiddle.Y), spotInTheBox), rightEdge = AtDepthOf(new Vector2(wanted.End.X, boxMiddle.Y), spotInTheBox);
            Vector3 topEdge = AtDepthOf(new Vector2(boxMiddle.X, wanted.Position.Y), spotInTheBox), bottomEdge = AtDepthOf(new Vector2(boxMiddle.X, wanted.End.Y), spotInTheBox);
            Quaternion turnBeforeBox = _rig.Orientation;
            float distanceBeforeBox = _rig.Distance;
            BoxDown(wanted.Position);
            Vector2 partWay = wanted.Position + boxSize * 0.6f;
            BoxMove(wanted.Position, partWay);
            await Frames(2);
            Check("display: dragging draws the box and does not turn the model",
                _zoomBand.Visible && _zoomBand.Box is { } bandNow && bandNow.Position.DistanceTo(wanted.Position) < 0.5f && bandNow.Size.DistanceTo(boxSize * 0.6f) < 0.5f
                && _rig.Orientation.AngleTo(turnBeforeBox) < 1e-5f && Mathf.Abs(_rig.Distance - distanceBeforeBox) < 1e-4f);
            BoxMove(partWay, wanted.End);
            await Snapshot("display-12-zoom-box");
            BoxUp(wanted.End);
            Check("display: letting go ends the box: one box, one zoom", !_zoomBoxWanted && !_input.BoxMode && !_zoomBand.Visible && !_toolHint.Visible);
            await ViewSettled();
            Vector2 viewMiddle = _rig.Camera.UnprojectPosition(_rig.Pivot);
            float nowWide = _rig.Camera.UnprojectPosition(rightEdge).X - _rig.Camera.UnprojectPosition(leftEdge).X;
            float nowHigh = _rig.Camera.UnprojectPosition(bottomEdge).Y - _rig.Camera.UnprojectPosition(topEdge).Y;
            Check($"display: the bone under the box's middle comes to the middle of the view, turned as it was ({_rig.Pivot.DistanceTo(spotInTheBox):0.000} mm off)",
                spotInTheBox.Length() > 29f && _rig.Pivot.DistanceTo(spotInTheBox) < 0.05f && _rig.Camera.UnprojectPosition(spotInTheBox).DistanceTo(viewMiddle) < 1f && _rig.Orientation.AngleTo(turnBeforeBox) < 1e-5f);
            Check($"display: what the box held now fills the view ({nowWide:0} of {_viewArea.Size.X:0} pixels across, {nowHigh:0} of {_viewArea.Size.Y:0} down)",
                Mathf.Abs(nowWide - _viewArea.Size.X) < 3f && Mathf.Abs(nowHigh - _viewArea.Size.Y) < 3f);
            await Snapshot("display-13-zoomed-to-the-box");

            // A box by a real drag of the mouse, pushed through the window at a spot of the view with nothing over it.
            _rig.ResetView(snap: true);
            await Frames(2);
            Vector2 pressAt = Vector2.Zero;
            foreach ((float right, float up) in new[] { (0f, 0f), (6f, -8f), (-8f, 6f), (10f, 10f), (-10f, -10f), (0f, 14f) })
            {
                Vector2 at = Screen(right, up);
                GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, inLocalCoords: true);
                await Frames(1);
                if (GetViewport().GuiGetHoveredControl() == null) { pressAt = at; break; }
            }
            Vector2 letGoAt = pressAt + new Vector2(_viewArea.Size.X * 0.2f, _viewArea.Size.Y * 0.2f);
            float distanceBeforeDrag = _rig.Distance;
            Quaternion turnBeforeDrag = _rig.Orientation;
            MenuChosen(DisplayZoomBox);
            GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = pressAt, GlobalPosition = pressAt, ButtonMask = MouseButtonMask.Left }, inLocalCoords: true);
            Vector2 lastAt = pressAt;
            for (int stride = 1; stride <= 5; stride++)
            {
                Vector2 here = pressAt.Lerp(letGoAt, stride / 5f);
                GetViewport().PushInput(new InputEventMouseMotion { Position = here, GlobalPosition = here, Relative = here - lastAt, ButtonMask = MouseButtonMask.Left }, inLocalCoords: true);
                lastAt = here;
            }
            bool bandFollowed = _zoomBand.Visible && _zoomBand.Box is { } pulled && pulled.Size.DistanceTo(letGoAt - pressAt) < 1f;
            GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = letGoAt, GlobalPosition = letGoAt }, inLocalCoords: true);
            await ViewSettled();
            Check($"display: from the menu, a real drag of the mouse on the view draws the box and zooms to it (the eye went from {distanceBeforeDrag:0} to {_rig.Distance:0} mm{(bandFollowed ? "" : "; the box did not follow the pointer")})",
                pressAt != Vector2.Zero && bandFollowed && !_zoomBoxWanted && _rig.Distance < distanceBeforeDrag * 0.3f && _rig.Orientation.AngleTo(turnBeforeDrag) < 1e-5f);

            // Leaving without a box: Escape, or Z again; and a slip of the hand is not a box.
            _rig.ResetView(snap: true);
            await Frames(2);
            int featuresBeforeBox = _modelPanel.AllAnnotations().Count();
            _modelPanel.StartPicking(AnnotationKind.Point);
            BoxKey(Key.Z);
            _input._Input(new InputEventKey { Keycode = Key.Escape, Pressed = true });
            Check("display: Escape leaves the box, and a feature being placed at the time goes on being placed", !_zoomBoxWanted && !_input.BoxMode && _modelPanel.IsPicking && !_toolHintText.Text.Contains("box"));
            BoxKey(Key.Z);
            BoxDown(Screen(0f, 0f));
            BoxMove(Screen(0f, 0f), Screen(0f, 0f) + new Vector2(3f, 2f));
            BoxUp(Screen(0f, 0f) + new Vector2(3f, 2f));
            await Frames(2);
            Check("display: a press with hardly a drag is not a box: nothing moves, nothing is placed, and the box is still wanted",
                _zoomBoxWanted && !_rig.IsMoving && Mathf.Abs(_rig.Distance - distanceBeforeBox) < 1e-3f && _modelPanel.AllAnnotations().Count() == featuresBeforeBox && _modelPanel.IsPicking);
            Rect2 halfView = new(Screen(0f, 0f) - _viewArea.Size * 0.25f, _viewArea.Size * 0.5f);
            BoxDown(halfView.Position);
            BoxMove(halfView.Position, halfView.End);
            BoxUp(halfView.End);
            await ViewSettled();
            Check("display: a box can be drawn while a feature is being placed, and places nothing",
                !_zoomBoxWanted && _rig.Distance < distanceBeforeBox * 0.6f && _modelPanel.IsPicking && _modelPanel.AllAnnotations().Count() == featuresBeforeBox);
            _modelPanel.CancelPicking();
            BoxKey(Key.Z);
            BoxKey(Key.Z);
            Check("display: Z a second time stops asking", !_zoomBoxWanted && !_input.BoxMode);

            // A box over bare background, and one whose middle is bare.
            _rig.ResetView(snap: true);
            await Frames(2);
            Vector3 middleBefore = _rig.Pivot, aheadBefore = -_rig.Camera.GlobalBasis.Z;
            Rect2 emptyBox = new(_viewArea.GlobalPosition + new Vector2(12f, 12f), new Vector2(_viewArea.Size.X * 0.1f, _viewArea.Size.Y * 0.1f));
            bool bareIsBare = !TryPick(emptyBox.Position, out _, out _) && !TryPick(emptyBox.End, out _, out _) && !TryPick(emptyBox.GetCenter(), out _, out _);
            Vector3 bareMiddle = AtDepthOf(emptyBox.GetCenter(), middleBefore);
            bool wentToBare = ZoomToBox(emptyBox);
            await ViewSettled();
            Check("display: a box over bare background still zooms, at the depth of the centre of the view",
                bareIsBare && wentToBare && _rig.Pivot.DistanceTo(bareMiddle) < 0.05f && Mathf.Abs((_rig.Pivot - middleBefore).Dot(aheadBefore)) < 0.01f && Mathf.Abs(_rig.Distance / distanceBeforeBox - 0.1f) < 0.005f);
            _rig.ResetView(snap: true);
            await Frames(2);
            float ballOnScreen = _rig.Camera.UnprojectPosition(_rig.Pivot + _rig.Camera.GlobalBasis.X * 30f).DistanceTo(_rig.Camera.UnprojectPosition(_rig.Pivot));
            Vector2 justOff = _rig.Camera.UnprojectPosition(_rig.Pivot) + new Vector2(-1f, -1f).Normalized() * (ballOnScreen + 40f);
            bool justOffIsBare = !TryPick(justOff, out _, out _);
            ZoomToBox(new Rect2(justOff - new Vector2(120f, 120f), new Vector2(240f, 240f)));
            await ViewSettled();
            Check($"display: a box whose middle is bare goes to the bone in it nearest the middle (the view's centre is {_rig.Pivot.Length():0.0} mm from the ball's)",
                justOffIsBare && Mathf.Abs(_rig.Pivot.Length() - 30f) < 0.6f);

            // In the parallel view the box closes in by the same share.
            _rig.ResetView(snap: true);
            MenuChosen(DisplayParallel);
            await Frames(2);
            float sizeBeforeBox = _rig.Camera.Size;
            ZoomToBox(halfView);
            await ViewSettled();
            Check("display: in the parallel view a box over half the view shows half as much", Mathf.Abs(_rig.Camera.Size / sizeBeforeBox - 0.5f) < 0.005f);
            MenuChosen(DisplayPerspective);

            // A box by touch: one finger draws it; a second finger gives the view back to the two of them.
            _rig.ResetView(snap: true);
            await Frames(2);
            void BoxTouch(int finger, Vector2 at, bool down) => _input._UnhandledInput(new InputEventScreenTouch { Index = finger, Position = at, Pressed = down });
            void BoxFinger(int finger, Vector2 from, Vector2 to) => _input._UnhandledInput(new InputEventScreenDrag { Index = finger, Position = to, Relative = to - from });
            SetZoomBox(true);
            BoxTouch(0, halfView.Position, true);
            BoxFinger(0, halfView.Position, halfView.GetCenter());
            bool fingerDrew = _zoomBand.Visible && _rig.Orientation.AngleTo(turnBeforeBox) < 1e-5f;
            BoxTouch(1, halfView.End, true);
            bool secondFingerDropped = !_zoomBand.Visible && _zoomBoxWanted;
            BoxTouch(1, halfView.End, false);
            BoxTouch(0, halfView.GetCenter(), false);
            await Frames(2);
            Check("display: by touch one finger draws the box, and a second finger drops it without zooming", fingerDrew && secondFingerDropped && _zoomBoxWanted && Mathf.Abs(_rig.Distance - distanceBeforeBox) < 1e-3f);
            BoxTouch(0, halfView.Position, true);
            BoxFinger(0, halfView.Position, halfView.End);
            BoxTouch(0, halfView.End, false);
            await ViewSettled();
            // The front of the ball is 30 mm nearer than its middle, and it is the front that the box is over.
            Check("display: one finger dragged and lifted zooms to the box", !_zoomBoxWanted && Mathf.Abs(_rig.Distance - (distanceBeforeBox - 30f) * 0.5f) < 0.5f);

            // Direction marks: three named arrows at the centre of the view, from the scan's set-up.
            _rig.ResetView(snap: true);
            await Frames(2);
            Check("display: direction marks are not shown until asked for", !_directionMarksShown && !_directionMarks.Visible);
            bool asStartedBeforeMarks = DisplayIsAsStarted;
            MenuChosen(DisplayDirections);
            await Frames(2);
            Vector2 marksMiddle = _rig.Camera.UnprojectPosition(_rig.Pivot);
            bool marksHaveMiddle = _directionMarks.Middle(out Vector2 drawnMiddle);
            Check("display: the marks name the scan's three directions: front, top, and for a bone of the midline the body's right",
                _directionMarksShown && _directionMarks.Visible && _directionMarks.Count == 3
                && _directionMarks.NameOf(0) == "Anterior" && _directionMarks.NameOf(1) == "Superior" && _directionMarks.NameOf(2) == "Right");
            Check("display: they start at the centre of the view; seen from the front, the front points at the viewer, the top is up and the body's right is on the viewer's left",
                marksHaveMiddle && drawnMiddle.DistanceTo(marksMiddle) < 1f
                && _directionMarks.TipOf(0).Depth > 0.999f && _directionMarks.TipOf(0).At.DistanceTo(marksMiddle) < 1f
                && _directionMarks.TipOf(1).At.DistanceTo(marksMiddle + new Vector2(0f, -Bones.View.DirectionMarks.Reach)) < 1f
                && _directionMarks.TipOf(2).At.DistanceTo(marksMiddle + new Vector2(-Bones.View.DirectionMarks.Reach, 0f)) < 1f);
            Check("display: the marks are a thing shown, like the rulers: the state line does not name them, and the display is no longer as it started",
                StateLineNow().Count == 0 && !DisplayIsAsStarted);
            _rig.OrbitBy(new Vector2(170f, -95f));
            _rig.RollBy(0.4f);
            await Frames(2);
            bool marksFollow = true;
            ModelOrientation marked = OrientationOnShow()!;
            BodyDirection[] threeWays = { BodyDirection.Anterior, BodyDirection.Superior, BodyDirection.Right };
            for (int mark = 0; mark < 3; mark++)
            {
                Vector3 way = V(AnatomicalFrame.DirectionOf(marked, threeWays[mark])).Normalized();
                Vector2 seen = _rig.Camera.UnprojectPosition(_rig.Pivot + way * 0.5f) - _rig.Camera.UnprojectPosition(_rig.Pivot);
                Vector2 arrow = _directionMarks.TipOf(mark).At - drawnMiddle;
                // An arrow points on the screen the way its direction of the model does.
                marksFollow &= arrow.Length() < 6f || Mathf.Abs(arrow.AngleTo(seen)) < 0.03f;
            }
            Check("display: turned with the model, each arrow still points the way that direction of the model does", marksFollow);
            await Snapshot("display-14-direction-marks");
            ModelSettings leftBone = new() { Orientation = marked, Labels = AnatomicalFrame.LabelsFor("general", Side.Left) };
            UseDirectionsOf(leftBone, Side.Left);
            Vector3 bodysLeft = V(AnatomicalFrame.DirectionOf(marked, BodyDirection.Left)).Normalized();
            Vector2 leftSeen = _rig.Camera.UnprojectPosition(_rig.Pivot + bodysLeft * 0.5f) - _rig.Camera.UnprojectPosition(_rig.Pivot);
            Check("display: for a bone of the left side the third arrow is Lateral and points to the body's left",
                _directionMarks.NameOf(2) == "Lateral" && Mathf.Abs((_directionMarks.TipOf(2).At - drawnMiddle).AngleTo(leftSeen)) < 0.03f);
            UseDirectionsOf(new ModelSettings { Orientation = marked, Labels = AnatomicalFrame.LabelsFor("limb", Side.Right) }, Side.Right);
            Check("display: for a bone of the right side it is Lateral too, to the body's right, and the names are the scan's own family of names",
                _directionMarks.NameOf(2) == "Lateral" && _directionMarks.NameOf(1) == "Proximal");
            UseDirectionsOf(null, Side.Midline);
            RefreshDisplayMenus();
            Check("display: a scan whose views have not been set up gets no marks: nothing is guessed, and the menu's line says why none show",
                _directionMarks.Count == 0 && _directionMarksShown && _displayMenus[0].Menu.GetItemText(_displayMenus[0].Menu.GetItemIndex(DisplayDirections)).Contains("not set up"));
            RefreshViews(goHome: false);
            RefreshDisplayMenus();
            Check("display: the marks come back with the scan's own set-up", _directionMarks.Count == 3 && _directionMarks.NameOf(2) == "Right"
                && _displayMenus[0].Menu.GetItemText(_displayMenus[0].Menu.GetItemIndex(DisplayDirections)) == "Direction marks");
            MenuChosen(DisplayWhite);
            Check("display: on a light background the marks are written dark", _directionMarks.OnLight);
            MenuChosen(DisplayDark);
            MenuChosen(DisplayDirections);
            Check("display: the same line of the menu takes the marks away", !_directionMarksShown && !_directionMarks.Visible && DisplayIsAsStarted == asStartedBeforeMarks);
            MenuChosen(DisplayDirections);
            _rig.ResetView(snap: true);
            await Frames(2);

            MenuChosen(DisplayTriangles);
            MenuChosen(DisplayEdges);
            MenuChosen(DisplayReliefStrong);
            MenuChosen(DisplayReset);
            Check("display: putting the display back takes every aid off as well",
                !_rig.Parallel && _surfaceMode == SurfaceMode.AsScanned && _backdrop == Backdrop.Dark && _meshes[0].MaterialOverride == asScanned && StateLineNow().Count == 0
                && !_triangles && !_insideTint && !_edgeShading && !_scaleBarShown && _relief == Relief.Soft && MarkedParts(_subject) == 0 && !_scaleBar.Visible && !_edgeQuad.Visible && Mathf.IsEqualApprox(_environment.SsaoLightAffect, ReliefLook(Relief.Soft).LightAffect)
                && !_directionMarksShown && !_directionMarks.Visible);
            _rig.ResetView(snap: true);
            await Frames(2);

            // ---- The magnifier while placing points (V-28, D-154).
            PopupMenu displayMenu = _displayMenus[0].Menu;
            int magnifierLine = displayMenu.GetItemIndex(DisplayLoupe);
            Check("magnifier: the Display menu has it after the direction marks, ticked as the app starts, with M as its key",
                _loupeOn && DisplayIsAsStarted && magnifierLine == displayMenu.GetItemIndex(DisplayDirections) + 1 && displayMenu.IsItemChecked(magnifierLine)
                && displayMenu.GetItemText(magnifierLine) == "Magnifier while placing points  (M)" && displayMenu.GetItemTooltip(magnifierLine).Contains("4 times closer"));
            Vector2 overBall = Screen(10f, 8f);
            _loupeHeldAt = overBall;
            await Frames(2);
            Check("magnifier: with nothing being placed it does not show", !_loupe.Visible && !_modelPanel.IsPicking);
            _modelPanel.StartPicking(AnnotationKind.Distance);
            await Frames(2);
            TryPick(overBall, out Vector3 underPointer, out _);
            TryPick(overBall + new Vector2(6f, 0f), out Vector3 besidePointer, out _);
            TryPick(overBall + new Vector2(0f, -6f), out Vector3 abovePointer, out _);
            Vector2 magnifierMiddle = _loupeView == null ? Vector2.Zero : new Vector2(_loupeView.Size.X, _loupeView.Size.Y) * 0.5f;
            float magnifierPixels = _loupeView == null ? 0f : _loupeView.Size.X / (2f * Loupe.Radius);
            Vector2 seenUnder = _loupeCamera?.UnprojectPosition(underPointer) ?? Vector2.Inf;
            Vector2 seenBeside = (_loupeCamera?.UnprojectPosition(besidePointer) ?? Vector2.Inf) - seenUnder;
            Vector2 seenAbove = (_loupeCamera?.UnprojectPosition(abovePointer) ?? Vector2.Inf) - seenUnder;
            float closer = 6f * Loupe.Strength * magnifierPixels;
            Check($"magnifier: while a point is being placed it shows the spot under the pointer at its middle ({seenUnder.DistanceTo(magnifierMiddle):0.00} px off), "
                + $"{Loupe.Strength:0} times closer ({seenBeside.X:0.0} and {-seenAbove.Y:0.0} px for 6 px of the view, {closer:0.0} wanted), and the right way round",
                _loupe.Visible && _loupeView != null && seenUnder.DistanceTo(magnifierMiddle) < 1f
                && Mathf.Abs(seenBeside.X - closer) < 1.5f && Mathf.Abs(seenBeside.Y) < 1f && Mathf.Abs(-seenAbove.Y - closer) < 1.5f && Mathf.Abs(seenAbove.X) < 1f);
            Vector2 magnifierCentre = _loupe.Position + new Vector2(Loupe.Radius, Loupe.Radius);
            Check("magnifier: it sits above and to the right of the pointer, clear of it, inside the open view, and takes no clicks",
                magnifierCentre.X > overBall.X && magnifierCentre.Y < overBall.Y && magnifierCentre.DistanceTo(overBall) >= Loupe.Radius + Loupe.Gap - 0.5f
                && _viewArea.GetGlobalRect().Encloses(_loupe.GetGlobalRect()) && _loupe.MouseFilter == Control.MouseFilterEnum.Ignore);
            Rect2 openView = _viewArea.GetGlobalRect();
            Vector2 nearTopRight = Loupe.CentreFor(new Vector2(openView.End.X - 30f, openView.Position.Y + 30f), openView);
            Vector2 nearTopLeft = Loupe.CentreFor(new Vector2(openView.Position.X + 30f, openView.Position.Y + 30f), openView);
            Vector2 nearBottomRight = Loupe.CentreFor(new Vector2(openView.End.X - 30f, openView.End.Y - 30f), openView);
            Check("magnifier: near an edge of the view it goes to the other side of the pointer (below and left at the top right, below and right at the top left, above and left at the bottom right)",
                nearTopRight.X < openView.End.X - 30f && nearTopRight.Y > openView.Position.Y + 30f
                && nearTopLeft.X > openView.Position.X + 30f && nearTopLeft.Y > openView.Position.Y + 30f
                && nearBottomRight.X < openView.End.X - 30f && nearBottomRight.Y < openView.End.Y - 30f);
            // (A slow frame skips a draw after one that drew: below, each step starts as after a frame that did not. With nothing moving it is
            // still drawn every half second, which over a stretch of T can come round floor(T / half a second) + 1 times.)
            int drawsStill = _loupeDraws;
            ulong stillFrom = Time.GetTicksMsec();
            await Frames(3);
            int drawsWhileStill = _loupeDraws - drawsStill;
            ulong stillFor = Time.GetTicksMsec() - stillFrom;
            _loupeHeldAt = overBall + new Vector2(3f, 2f);
            _loupeDrewLastFrame = false;
            int drawsBeforeMove = _loupeDraws;
            await Frames(1);
            int drawsOnAMove = _loupeDraws - drawsBeforeMove;
            Check($"magnifier: it is drawn again only when something moves ({drawsWhileStill} draws in three still frames of {stillFor} ms, {drawsOnAMove} for a move of the pointer)",
                drawsWhileStill <= (int)(stillFor / LoupeIdleMsec) + (stillFor >= LoupeIdleMsec ? 1 : 0) && drawsOnAMove == 1);
            await Frames(1);
            Check("magnifier: and its second view is left undrawn between", _loupeView!.RenderTargetUpdateMode == SubViewport.UpdateMode.Disabled);
            int drawsBeforeTap = _loupeDraws;
            OnTap(overBall);
            _loupeDrewLastFrame = false;
            await Frames(1);
            Check("magnifier: a point placed is drawn into it at once, the pointer not having moved", _loupeDraws == drawsBeforeTap + 1 && _modelPanel.IsPickingMany && _modelPanel.PointsPicked == 1);
            await Snapshot("magnifier-1-placing");
            _loupeDrewLastFrame = false;
            ShowLoupeAt(overBall + new Vector2(2f, 2f), slow: true);
            int drawsSlow = _loupeDraws;
            ShowLoupeAt(overBall + new Vector2(4f, 4f), slow: true);
            bool skippedWhenSlow = _loupeDraws == drawsSlow;
            ShowLoupeAt(overBall + new Vector2(6f, 6f), slow: true);
            Check("magnifier: when the window runs slowly it is drawn every other frame only", skippedWhenSlow && _loupeDraws == drawsSlow + 1);
            _loupeHeldAt = new Vector2(openView.Position.X + 24f, openView.End.Y - 24f);
            await Frames(2);
            Check("magnifier: off the bone it does not show: there is nothing there to place a point on", !_loupe.Visible && _loupeView.RenderTargetUpdateMode == SubViewport.UpdateMode.Disabled);
            _loupeHeldAt = null;
            _pointerOnView = null;
            _input._UnhandledInput(new InputEventMouseMotion { Position = overBall, Relative = Vector2.Zero });
            await Frames(2);
            bool followsPointer = _pointerOnView == overBall && _loupe.Visible;
            _input._UnhandledInput(new InputEventMouseMotion { Position = overBall, Relative = Vector2.Zero, ButtonMask = MouseButtonMask.Left });
            await Frames(2);
            Check("magnifier: it follows the pointer's moves over the view, and goes while a button is held down (the view is being turned)", followsPointer && _pointerOnView == null && !_loupe.Visible);
            _loupeHeldAt = overBall;
            SetParallel(true);
            await ViewSettled();
            Vector2 overBallParallel = Screen(10f, 8f);
            _loupeHeldAt = overBallParallel;
            await Frames(2);
            TryPick(overBallParallel, out Vector3 underParallel, out _);
            TryPick(overBallParallel + new Vector2(6f, 0f), out Vector3 besideParallel, out _);
            Vector2 seenParallel = _loupeCamera!.UnprojectPosition(underParallel);
            float besideParallelSeen = _loupeCamera.UnprojectPosition(besideParallel).X - seenParallel.X;
            Check($"magnifier: in the parallel view as well ({seenParallel.DistanceTo(magnifierMiddle):0.00} px off the middle, {besideParallelSeen:0.0} px for 6 px of the view)",
                _loupe.Visible && _loupeCamera.Projection == Camera3D.ProjectionType.Orthogonal && seenParallel.DistanceTo(magnifierMiddle) < 1f && Mathf.Abs(besideParallelSeen - closer) < 1.5f);
            SetParallel(false);
            await ViewSettled();
            _loupeHeldAt = Screen(10f, 8f);
            MenuChosen(DisplayLoupe);
            await Frames(2);
            Check("magnifier: the menu's line switches it off, and that is kept with the layout",
                !_loupeOn && !_loupe.Visible && !displayMenu.IsItemChecked(displayMenu.GetItemIndex(DisplayLoupe)) && !LayoutNow().GetValue("display", "magnifier", true).AsBool() && !DisplayIsAsStarted);
            _UnhandledKeyInput(new InputEventKey { Keycode = Key.M, Pressed = true });
            await Frames(2);
            bool backByKey = _loupeOn && _loupe.Visible && _modelPanel.IsPicking;
            MenuChosen(DisplayLoupe);
            MenuChosen(DisplayReset);
            Check("magnifier: M switches it back on while placing, and putting the display back as it started switches it on too", backByKey && _loupeOn && DisplayIsAsStarted);
            _modelPanel.CancelPicking();
            await Frames(2);
            Check("magnifier: once nothing is being placed it goes", !_loupe.Visible && !_modelPanel.IsPicking);
            _loupeHeldAt = null;
            _rig.ResetView(snap: true);
            await Frames(2);

            // ---- A colour map: curvature, red where the bone bulges and blue where it is hollow (V-04, D-155).
            async Task MapDrawn()
            {
                for (int i = 0; i < 60 * 120 && (_surface == null || _mapDrawn == null || !IsWanted(_mapDrawn, _surface) || _mapDrawnOn != _subject) && _mapProblem.Length == 0; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await Frames(2);
            }
            // Maps are kept in the temporary folder, as they are in the person's data folder.
            string mapsKept = Path.Combine(project, "maps");
            _mapStoreOverride = mapsKept;
            PopupMenu mapMenu = _displayMenus[0].ColourMap;
            RefreshDisplayMenus();
            Check("colour map: the Display menu has one after Slice, with None ticked and three levels of detail, Medium ticked; none is drawn and there is no key",
                displayMenu.GetItemIndex(DisplaySubColourMap) == displayMenu.GetItemIndex(DisplaySubSection) + 1 && displayMenu.GetItemText(displayMenu.GetItemIndex(DisplaySubColourMap)) == "Colour map"
                && mapMenu.IsItemChecked(mapMenu.GetItemIndex(DisplayMapNone)) && !mapMenu.IsItemChecked(mapMenu.GetItemIndex(DisplayMapCurvature))
                && mapMenu.IsItemChecked(mapMenu.GetItemIndex(DisplayMapMedium)) && mapMenu.GetItemText(mapMenu.GetItemIndex(DisplayMapCurvature)) == "Curvature: convex and concave"
                && _colourMap == ColourMap.None && !_mapLegend.Visible && _meshes.All(m => m.GetNodeOrNull(ColourMapName) == null));
            MenuChosen(DisplayMapCurvature);
            await Frames(1);
            bool saysWaiting = _mapLegend.Visible && _mapLegend.Waiting.Length > 0;
            ulong mapStarted = Time.GetTicksMsec();
            await MapDrawn();
            ulong mapTook = Time.GetTicksMsec() - mapStarted;
            MeshInstance3D? mapPart = _meshes.Count > 0 ? _meshes[0].GetNodeOrNull<MeshInstance3D>(ColourMapName) : null;
            await RightEdgeMapKeyTest(Check);
            Check($"colour map: chosen, the key says it is being worked out, then the map is laid over every part of the scan, sharing its mesh, its figures sent for every vertex ({mapTook} ms)",
                saysWaiting && _mapDrawn != null && _mapDrawnOn == _subject && _mapLegend.Waiting.Length == 0 && mapPart != null && mapPart.Mesh == _meshes[0].Mesh && mapPart.HasMeta(DrawnAidMark)
                && mapPart.CastShadow == GeometryInstance3D.ShadowCastingSetting.Off && Enumerable.Range(0, _meshes[0].Mesh.GetSurfaceCount()).All(s => mapPart.GetSurfaceOverrideMaterial(s) is ShaderMaterial)
                && _mapDrawn.Parts.Sum(p => p.Rows * MapWidth) >= _surface!.VertexCount && _mapDrawn.Parts.Count == _meshes.Sum(m => m.Mesh.GetSurfaceCount())
                && System.BitConverter.ToSingle(_mapDrawn.Parts[0].Bytes, 4 * 7) == _mapDrawn.Values[_surface.PointOfVertex(7)]);
            Vector2 mapSpot = Screen(12f, 20f);
            TryPickSurface(mapSpot, out Vector3 mapPoint, out _);
            float onTheBall = MapFigureNear(mapPoint);
            (string mapHere, float? mapHereAt) = MapValueAt(mapSpot);
            Check($"colour map: on the test ball, of radius 30, it is convex, one over the radius ({onTheBall:0.00000}; 1/30 = 0.03333), and under the pointer the key says so (\"{mapHere}\")",
                Mathf.Abs(onTheBall - 1f / 30f) < 1f / 30f * 0.03f && mapHere.StartsWith("Here: convex, r ") && (mapHere.Contains("r 29.") || mapHere.Contains("r 30.")) && mapHereAt is > 0.5f);
            _loupeHeldAt = mapSpot;
            await Frames(2);
            Check($"colour map: the key names the map, its patch and its scale's ends, and the value under the pointer with a mark on its bar ({_mapLegend.Under}; {_mapLegend.TopNote})",
                _mapLegend.Title == "Curvature" && _mapLegend.Under == $"over {Measure.Show(_mapDrawn!.Radius)} round each point" && _mapLegend.TopName == "Convex" && _mapLegend.BottomName == "Concave"
                && _mapLegend.MiddleName == "Flat" && _mapLegend.TopNote.StartsWith("r ") && _mapLegend.Here == mapHere && _mapLegend.HereAt is > 0f);
            _loupeHeldAt = new Vector2(openView.Position.X + 24f, openView.End.Y - 24f);
            await Frames(2);
            Check("colour map: off the bone the key says nothing of a value", _mapLegend.Here.Length == 0 && _mapLegend.HereAt == null);
            _loupeHeldAt = mapSpot;
            await Frames(2);
            await Snapshot("colourmap-1-curvature");
            Check("colour map: it is named on the line at the foot of the view, the Display menu's line says which, and the display is not as it started",
                StateLineNow().Contains("Curvature map") && !DisplayIsAsStarted && displayMenu.GetItemText(displayMenu.GetItemIndex(DisplaySubColourMap)) == "Colour map  (curvature)"
                && mapMenu.IsItemChecked(mapMenu.GetItemIndex(DisplayMapCurvature)));
            Check("colour map: its key fits the window: the middle column still fits a 900-line window with it showing", _viewArea.GetParent<Control>().GetCombinedMinimumSize().Y <= 900f);
            Check("colour map: its shader leaves out what a slice cuts away, as the bone's does, and draws a hair nearer the eye than the bone",
                MapShader().Code.Contains("bones_cut_away") && MapShader().Code.Contains("seen.z += lift"));
            double mediumRadius = _mapDrawn.Radius;
            MenuChosen(DisplayMapBroad);
            await MapDrawn();
            Check($"colour map: broad detail measures over a larger patch ({_mapDrawn?.Radius:0.0} mm against {mediumRadius:0.0}), worked out afresh, still one over the radius on the ball; the choice is kept with the layout",
                _mapDrawn is { Detail: SurfaceCurvature.Detail.Broad } broadMap && broadMap.Radius > mediumRadius * 2 && Mathf.Abs(MapFigureNear(mapPoint) - 1f / 30f) < 1f / 30f * 0.05f
                && LayoutNow().GetValue("display", "map_detail", 1).AsInt32() == (int)SurfaceCurvature.Detail.Broad && _maps.Count(m => m.Surface == _surface) == 2);
            MenuChosen(DisplayMapMedium);
            await Frames(2);
            Check("colour map: going back to a level of detail already worked out is at once", _mapDrawn is { Detail: SurfaceCurvature.Detail.Medium } && _mapLegend.Waiting.Length == 0);
            OpenColourMapLegendMenu(new Vector2(500f, 300f));
            await Frames(1);
            Check("colour map: a right-click on its key offers the same choices, and then the map's look: four sets of colours, your own, reverse, the range window and putting them back",
                _mapLegendMenu is { Visible: true } legendMenu && legendMenu.ItemCount == 17 && legendMenu.IsItemChecked(legendMenu.GetItemIndex(DisplayMapCurvature))
                && legendMenu.IsItemChecked(legendMenu.GetItemIndex(DisplayMapStandard)) && !legendMenu.IsItemChecked(legendMenu.GetItemIndex(DisplayMapReverse))
                && legendMenu.IsItemDisabled(legendMenu.GetItemIndex(DisplayMapLookBack)) && legendMenu.GetItemText(legendMenu.GetItemIndex(DisplayMapRange)) == "Range, strength and own colours…");
            _mapLegendMenu?.Hide();
            RefreshDisplayMenus();
            Check("colour map look: only on the key's own menu: Display > Colour map is as it was", mapMenu.ItemCount == 7 && mapMenu.GetItemIndex(DisplayMapStandard) < 0 && mapMenu.GetItemIndex(DisplayMapRange) < 0);

            // ---- The map's look (R-30): colours, which way they run, strength, the bone showing through, a typed range.
            ShaderMaterial MapMaterial() => (ShaderMaterial)_meshes[0].GetNodeOrNull<MeshInstance3D>(ColourMapName)!.GetSurfaceOverrideMaterial(0);
            bool ShaderColour(string name, string colour)
            {
                Vector3 drawn = MapMaterial().GetShaderParameter(name).AsVector3();
                Color wanted = Color.FromHtml(colour);
                return drawn.DistanceTo(new Vector3(wanted.R, wanted.G, wanted.B)) < 1e-4f;
            }
            MenuChosen(DisplayMapColourBlind);
            await Frames(3);
            Check("colour map look: the set safe for colour-blind eyes reaches the map on the bone and its key at once, and is kept with the layout",
                ShaderColour("low_colour", "#5e3c99") && ShaderColour("middle_colour", "#f7f7f7") && ShaderColour("high_colour", "#e66101")
                && _mapLegend.TopColour == Color.FromHtml("#e66101") && _mapLegend.BottomColour == Color.FromHtml("#5e3c99") && _mapLegend.MiddleColour == Color.FromHtml("#f7f7f7")
                && LayoutNow().GetValue("display", "map_look_curvature", "").AsString().Contains("colour-blind") && _thicknessLook.IsAsStarted && !DisplayIsAsStarted);
            await Snapshot("colourmap-3-colour-blind-safe");
            MenuChosen(DisplayMapReverse);
            await Frames(3);
            Check("colour map look: reversed, bulges take the hollows' colour, on the bone and on the key", ShaderColour("high_colour", "#5e3c99") && _mapLegend.TopColour == Color.FromHtml("#5e3c99"));
            MenuChosen(DisplayMapReverse);
            MenuChosen(DisplayMapStandard);
            MenuChosen(DisplayMapRange);
            await Frames(3);
            Vector2 lookRoom = GetViewport().GetVisibleRect().Size;
            string scanHigh = _mapHighEdit.Text;
            Check($"colour map look: Range… opens a small window of its own beside the key, wholly inside the app's window, with the scan's own range in the unit on show ({scanHigh} mm)",
                _mapRangeWindow is { Visible: true, Exclusive: false } && _mapRangeWindow.Position.X >= 0 && _mapRangeWindow.Position.Y >= 30
                && _mapRangeWindow.Position.X + _mapRangeWindow.Size.X <= lookRoom.X && _mapRangeWindow.Position.Y + _mapRangeWindow.Size.Y <= lookRoom.Y
                && System.Math.Abs(double.Parse(scanHigh, System.Globalization.CultureInfo.InvariantCulture) - 1.0 / _mapDrawn!.Range) < 0.01 && _mapRangeFromScan.Disabled && _mapOwnMiddle.Visible);
            _mapStrength.Value = 1;
            await Frames(3);
            double barPlace = MapLook.Position(0.25 * _mapDrawn!.Range, -_mapDrawn.Range, _mapDrawn.Range, 2, curvature: true);
            (double R, double G, double B) coreColour = MapLook.ColourAt(_curvatureLook.Colours(false), barPlace);
            Color keyColour = _mapLegend.ColourAt(0.25f);
            Check($"colour map look: stronger colours reach the shader and the key's bar alike: a quarter of the way up the bar is as the bone is drawn there ({keyColour} against {coreColour})",
                MapMaterial().GetShaderParameter("strength").AsSingle() == 2f && _mapLegend.Strength == 2f && System.Math.Abs(barPlace - 0.75) < 1e-9
                && System.Math.Abs(keyColour.R - coreColour.R) < 0.01 && System.Math.Abs(keyColour.G - coreColour.G) < 0.01 && System.Math.Abs(keyColour.B - coreColour.B) < 0.01);
            _mapTint.Value = 0.5;
            await Frames(3);
            Check("colour map look: with the bone showing through, the map is blended over it by the tint, and the key's bar the same over a bone colour",
                MapMaterial().Shader == MapShader(seeThrough: true) && MapShader(seeThrough: true).Code.Contains("ALPHA = tint") && MapShader(seeThrough: true).Code.Contains("blend_mix")
                && !MapShader().Code.Contains("ALPHA") && MapMaterial().GetShaderParameter("tint").AsSingle() == 0.5f && _mapLegend.Tint == 0.5f
                && _mapLegend.ColourAt(1f).IsEqualApprox(ColourMapLegend.BoneGround.Lerp(Color.FromHtml("#ec4647"), 0.5f)));
            await Snapshot("colourmap-4-strong-bone-through");
            _mapLowEdit.Text = "12";
            _mapHighEdit.Text = "x";
            UseTypedRange();
            Check("colour map look: a range that cannot be used is said so, and nothing changes", _mapRangeSaid.Text.Length > 0 && !_curvatureLook.RangeTyped);
            _mapHighEdit.Text = "15";
            _mapHighEdit.EmitSignal(LineEdit.SignalName.TextSubmitted, "15");
            await Frames(3);
            Check($"colour map look: a typed range, radii of 12 mm for hollows and 15 mm for bulges, reaches the shader, the key and the value under the pointer ({_mapLegend.TopNote}; {_mapLegend.BottomNote})",
                _curvatureLook is { Low: 12, High: 15 } && Mathf.IsEqualApprox(MapMaterial().GetShaderParameter("high").AsSingle(), 1f / 15f) && Mathf.IsEqualApprox(MapMaterial().GetShaderParameter("low").AsSingle(), -1f / 12f)
                && _mapLegend.TopNote.StartsWith("r 15") && _mapLegend.TopNote.EndsWith("(your range)") && _mapLegend.BottomNote.StartsWith("r 12") && !_mapRangeFromScan.Disabled
                && MapValueAt(mapSpot).At is float typedAt && Mathf.Abs(typedAt - Mathf.Min(1f, MapFigureNear(mapPoint) * 15f)) < 0.01f);
            SetUnits(LengthUnit.Inches);
            await Frames(2);
            Check($"colour map look: in inches the window shows the range in inches ({_mapHighEdit.Text})", _mapHighName.Text.Contains("(in)") && _mapHighEdit.Text == (15 / 25.4).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
            SetUnits(LengthUnit.Millimetres);
            _mapRangeFromScan.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(3);
            Check("colour map look: \"Set from the scan\" gives the scan's own range again", !_curvatureLook.RangeTyped && Mathf.IsEqualApprox(MapMaterial().GetShaderParameter("high").AsSingle(), (float)_mapDrawn!.Range));
            SetOwnMapColour(2, new Color(1f, 1f, 0f));
            await Frames(3);
            Check("colour map look: a colour of one's own chosen in the window is used at once, the others taken from the colours on show",
                _curvatureLook.Set == MapLook.Own && ShaderColour("high_colour", "#ffff00") && ShaderColour("low_colour", "#257de0") && _mapLegend.TopColour == Color.FromHtml("#ffff00"));
            MapLook lookKept = _curvatureLook.Copy();
            ConfigFile layoutKept = LayoutNow();
            _curvatureLook = new MapLook();
            LoadMapLooks(layoutKept);
            Check("colour map look: kept with the layout, it is read back the same", _curvatureLook.ToText() == lookKept.ToText() && _curvatureLook.Set == MapLook.Own);
            MenuChosen(DisplayMapLookBack);
            await Frames(3);
            Check("colour map look: \"Put the map's colours back\" draws it as the app starts, with one's own colours kept for later",
                _curvatureLook.IsAsStarted && _curvatureLook.HasOwn(false) && ShaderColour("high_colour", "#ec4647") && MapMaterial().Shader == MapShader() && MapMaterial().GetShaderParameter("strength").AsSingle() == 1f);
            MenuChosen(DisplayMapOwn);
            _thicknessLook.Set = MapLook.Grey;
            PutMapLooksBack();
            Check("colour map look: \"Put the display back\" puts every map's look back", _curvatureLook.IsAsStarted && _thicknessLook.IsAsStarted);
            _mapRangeWindow!.Hide();
            await Frames(3);
            Check("colour map: each map worked out is kept on the computer, named for its scan, map and surface",
                File.Exists(Path.Combine(mapsKept, MapStore.FileName(ball.SpecimenId, "curvature-medium", _surface!.PointCount, _surface.TriangleCount)))
                && File.Exists(Path.Combine(mapsKept, MapStore.FileName(ball.SpecimenId, "curvature-broad", _surface.PointCount, _surface.TriangleCount))));

            // ---- The thickness map (V-14, D-156).
            MenuChosen(DisplayMapThickness);
            await Frames(1);
            bool thicknessWaits = _mapLegend.Waiting.StartsWith("Working out the thickness") && _mapLegend.Title == "Thickness";
            await MapDrawn();
            (string thickHere, float? thickAt) = MapValueAt(mapSpot);
            float thickOnBall = MapFigureNear(mapPoint);
            RefreshDisplayMenus();
            Check($"thickness: chosen, it is worked out, and on the test ball, of radius 30, it is the ball's breadth, 60 ({thickOnBall:0.000}), through the whole of it; under the pointer \"{thickHere}\"",
                thicknessWaits && _mapDrawn is { Kind: ColourMap.Thickness, FromStore: false } && Mathf.Abs(thickOnBall - 60f) < 0.3f && thickHere.StartsWith("Here: ") && thickHere.EndsWith(" mm thick")
                && (thickHere.Contains("59.") || thickHere.Contains("60.")) && thickAt is > 0.5f);
            await Frames(2);
            await Snapshot("colourmap-2-thickness");
            Check("thickness: its key says thick at the top and thin at the foot, in its own colours, to the bone's next surface; the menu's line, the curvature's levels of detail greyed, and the line at the foot say so",
                _mapLegend.Title == "Thickness" && _mapLegend.TopName == "Thick" && _mapLegend.BottomName == "Thin" && _mapLegend.TopColour == ThickColour && _mapLegend.BottomColour == ThinColour
                && _mapLegend.Under == "from each point straight in to the bone's next surface" && _mapLegend.TooltipText.Contains("through the whole bone") && _mapLegend.TooltipText.Contains("the cortex's thickness")
                && displayMenu.GetItemText(displayMenu.GetItemIndex(DisplaySubColourMap)) == "Colour map  (thickness)" && mapMenu.IsItemChecked(mapMenu.GetItemIndex(DisplayMapThickness))
                && mapMenu.IsItemDisabled(mapMenu.GetItemIndex(DisplayMapMedium)) && StateLineNow().Contains("Thickness map") && !StateLineNow().Contains("Curvature map"));
            float[] thicknessWorkedOut = _mapDrawn!.Values;
            MenuChosen(DisplayMapNone);
            await Frames(2);
            _maps.Clear();
            MenuChosen(DisplayMapThickness);
            await MapDrawn();
            Check($"thickness: kept on the computer, it is read back the next time rather than worked out again ({_mapDrawn?.Seconds:0.000} s), the same",
                File.Exists(Path.Combine(mapsKept, MapStore.FileName(ball.SpecimenId, "thickness", _surface!.PointCount, _surface.TriangleCount)))
                && _mapDrawn is { FromStore: true } read && read.Values.SequenceEqual(thicknessWorkedOut));
            PutBack("Thickness map");
            await Frames(2);
            Check("thickness: its word on the line at the foot takes it off", _colourMap == ColourMap.None && _mapDrawn == null && !_mapLegend.Visible);
            MenuChosen(DisplayMapCurvature);
            await MapDrawn();
            PutBack("Curvature map");
            await Frames(2);
            Check("colour map: its word on the line at the foot takes it off: the map is gone from the scan, and the key with it",
                _colourMap == ColourMap.None && _mapDrawn == null && !_mapLegend.Visible && _meshes.All(m => m.GetNodeOrNull(ColourMapName) == null) && !StateLineNow().Contains("Curvature map"));
            MenuChosen(DisplayMapCurvature);
            await MapDrawn();
            MenuChosen(DisplayMapFine);
            MenuChosen(DisplayReset);
            await Frames(2);
            Check("colour map: putting the display back takes it off and the detail back to medium", _colourMap == ColourMap.None && _mapDetail == SurfaceCurvature.Detail.Medium && _mapDrawn == null && DisplayIsAsStarted);
            _loupeHeldAt = null;
            await Frames(2);

            // ---- Long work (R-40): one scheduler, the surface kept on the computer, the timing log, maps prepared in the background.
            Check($"long work: surfaces and maps are worked out on the long-work threads, {LongWork.Threads} of this computer's {System.Environment.ProcessorCount} processors at most (90 %)",
                LongWork.Threads == LongWork.ThreadsFor(LongWork.DefaultShare, System.Environment.ProcessorCount) && !_prepareMaps);
            SurfaceGraph builtFirst = _surface!;
            _surfaceTask = null;
            _surface = null;
            _surfaceFor = null;
            EnsureSurface();
            await WaitForSurface();
            string surfaceKeptAs = Path.Combine(mapsKept, SurfaceStore.FileName(ball.SpecimenId, builtFirst.VertexCount, builtFirst.TriangleCount * 3));
            string firstSurfaceLine = TimingLog.Recent.LastOrDefault(l => l.Split('\t')[1] == "surface") ?? "";
            _surfaceTask = null;
            _surface = null;
            _surfaceFor = null;
            EnsureSurface();
            await WaitForSurface();
            string secondSurfaceLine = TimingLog.Recent.LastOrDefault(l => l.Split('\t')[1] == "surface") ?? "";
            bool sameSurface = _surface != null && _surface.PointCount == builtFirst.PointCount && _surface.TriangleCount == builtFirst.TriangleCount
                && Enumerable.Range(0, 50).All(k => _surface.PositionOf(k * 37 % _surface.PointCount).SequenceEqual(builtFirst.PositionOf(k * 37 % builtFirst.PointCount)))
                && _surface.ShortestPath(0, _surface.PointCount - 1).SequenceEqual(builtFirst.ShortestPath(0, builtFirst.PointCount - 1));
            Check($"long work: the scan's surface is kept on the computer beside its maps and read back the next time, the same ({Path.GetFileName(surfaceKeptAs)})",
                File.Exists(surfaceKeptAs) && firstSurfaceLine.EndsWith("worked out") && secondSurfaceLine.EndsWith("read from the computer") && sameSurface);
            Check("long work: each step's time goes into the timing log: the surface, each map worked out or read back, and its sending to the graphics card",
                TimingLog.Recent.Any(l => l.Split('\t') is { Length: 10 } c && c[1] == "map curvature-medium" && c[2] == ball.SpecimenId && c[9] == "worked out")
                && TimingLog.Recent.Any(l => l.Split('\t') is { Length: 10 } c && c[1] == "map thickness" && c[9] == "read from the computer")
                && TimingLog.Recent.Any(l => l.Split('\t') is { Length: 10 } c && c[1].StartsWith("map upload ")) && TimingLog.Folder.Length == 0);

            // Maps prepared in the background once the scan has settled.
            _maps.Clear();
            foreach (string keptMap in Directory.GetFiles(mapsKept, "*.map")) File.Delete(keptMap);
            _prepareMaps = true;
            _prepFor = null;
            bool sawPreparing = false;
            int framesWhilePreparing = 0;
            ulong longestFrame = 0, lastFrameAt = Time.GetTicksMsec();
            for (int i = 0; i < 60 * 300 && (_surface == null || NextMapToPrepare(_surface) != null || _prepTask != null); i++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                ulong frameAt = Time.GetTicksMsec();
                if (_prepTask != null)
                {
                    framesWhilePreparing++;
                    longestFrame = System.Math.Max(longestFrame, frameAt - lastFrameAt);
                }
                lastFrameAt = frameAt;
                bool preparingNow = _preparingShown && OnNowButtons().Any(b => b.Text == PreparingWords && b.TooltipText.Contains("background"));
                if (preparingNow && !sawPreparing)
                {
                    // Held still (as while the model is turned) for the picture, which takes a few slow frames in a drawn run.
                    _handsOnMsec = 600000;
                    HandsOn();
                    await Snapshot("longwork-1-preparing-maps");
                    _handsOnMsec = HandsOnMsec;
                    _handsOnAt = 0;
                    lastFrameAt = Time.GetTicksMsec();
                }
                sawPreparing |= preparingNow;
            }
            await Frames(2);
            bool allPrepared = MapsToPrepare.All(m => _maps.Any(k => k.Surface == _surface && k.Kind == m.Kind && (m.Kind != ColourMap.Curvature || k.Detail == m.Detail)))
                && MapsToPrepare.All(m => File.Exists(Path.Combine(mapsKept, MapStore.FileName(ball.SpecimenId, MapName(m.Kind, m.Detail), _surface!.PointCount, _surface.TriangleCount))));
            bool headless = DisplayServer.GetName() == "headless";
            Check($"long work: once the scan is on show and settled, its maps are prepared in the background (curvature at each level, thickness) and kept; \"{PreparingWords}\" is in On now meanwhile, then goes; the window kept going ({framesWhilePreparing} frames, the longest {longestFrame} ms)",
                sawPreparing && allPrepared && !_preparingShown && _prepTask == null && !OnNowRows().Contains(PreparingWords)
                && framesWhilePreparing >= (headless ? 3 : 1) && (!headless || longestFrame < 500) && _colourMap == ColourMap.None && !StateLineNow().Contains(PreparingWords));
            MenuChosen(DisplayMapThickness);
            await Frames(2);
            Check("long work: a map prepared in the background shows at once when chosen, nothing worked out", _mapDrawn is { Kind: ColourMap.Thickness } && _mapTask == null && _mapLegend.Waiting.Length == 0);
            MenuChosen(DisplayMapNone);
            await Frames(2);

            // Clicking the words stops the preparing for this scan.
            _maps.Clear();
            foreach (string keptMap in Directory.GetFiles(mapsKept, "*.map")) File.Delete(keptMap);
            _prepFor = null;
            for (int i = 0; i < 60 * 60 && !_preparingShown; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            bool wasPreparing = _preparingShown;
            PutBack(PreparingWords);
            await Frames(3);
            Check("long work: clicking \"Preparing maps…\" stops the preparing for this scan; a map is then worked out when chosen, as before",
                wasPreparing && _prepStopped && _prepTask == null && !_preparingShown && !OnNowRows().Contains(PreparingWords));

            // Background work stands still while the person's hands are on the model, never what they wait for.
            _handsOnMsec = 600000;
            HandsOn();
            HoldBackgroundWhileHandsOn();
            bool heldWhileTurning = LongWork.BackgroundHeld;
            Task<int> heldJob = LongWork.StartInBackground(() => 1);
            await Frames(3);
            bool notStarted = !heldJob.IsCompleted;
            _handsOnMsec = HandsOnMsec;
            _handsOnAt = Time.GetTicksMsec() - 2 * HandsOnMsec;
            HoldBackgroundWhileHandsOn();
            for (int i = 0; i < 300 && !heldJob.IsCompleted; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Check("long work: while the person turns the model or draws, background work is held; a moment after, it goes on",
                heldWhileTurning && notStarted && !LongWork.BackgroundHeld && heldJob.IsCompletedSuccessfully);
            _prepareMaps = false;
            _prepStopped = false;
            _handsOnAt = 0;
            LongWork.BackgroundHeld = false;

            // ---- The advanced help's groundwork (R-61): its topics, and pictures made with everything but their subject hidden.
            List<HelpTopics.Topic> helpTopics = HelpTopics.ReadFolder(HelpFolder());
            Check($"help: the app reads its {helpTopics.Count} topics from its help folder, with no problems ({string.Join(", ", helpTopics.Select(t => t.Id))})",
                helpTopics.Count >= 5 && HelpTopics.ProblemsAcross(helpTopics).Count == 0 && helpTopics.Any(t => t.Id == "turning") && helpTopics.Any(t => t.Id == "curvature-map"));
            List<string> notAlone = new();
            bool snappedBone = false, snappedControl = false;
            foreach (HelpTopics.Picture recipe in helpTopics.SelectMany(t => t.Pictures))
            {
                ResetDisplay();
                UseDisplayWords(recipe.Display.Where(w => w != "none"));
                RefreshDisplayMenus();
                if (_colourMap != ColourMap.None) await MapDrawn();
                await Frames(2);
                await OpenForHelpPicture(recipe.Open);
                await Frames(2);
                bool alone = HelpRecipeHidesTheRest(recipe, out string showedToo);
                if (recipe.Open.Length > 0 && alone)
                {
                    HiddenForPicture hiddenNow = HideAllButSubject(recipe, out _);
                    await Snapshot("help-3-opened-" + recipe.Name);
                    ShowAgain(hiddenNow);
                }
                CloseAfterHelpPicture(recipe.Open);
                await Frames(2);
                if (!alone) notAlone.Add($"{recipe.Name}: {showedToo}");
                if ((recipe.Subject == "bone" && !snappedBone) || (recipe.Subject == "control" && !snappedControl && recipe.Control == "ColourMapLegend"))
                {
                    HiddenForPicture hiddenNow = HideAllButSubject(recipe, out _);
                    await Snapshot(recipe.Subject == "bone" ? "help-1-picture-of-the-bone-alone" : "help-2-picture-of-one-control-alone");
                    ShowAgain(hiddenNow);
                    snappedBone |= recipe.Subject == "bone";
                    snappedControl |= recipe.Subject == "control";
                }
            }
            ResetDisplay();
            await Frames(2);
            Check($"help pictures: every topic's recipe hides everything but its subject (the scan alone, or the one control), and all comes back after{(notAlone.Count > 0 ? ": " + string.Join("; ", notAlone) : "")}",
                notAlone.Count == 0 && GetNode<CanvasLayer>("Interface").Visible && _annotationLayer.Visible && _subject!.Visible && _gizmo.IsVisibleInTree() && _leftDock.IsVisibleInTree());
            List<HelpTopics.Picture> opening = helpTopics.SelectMany(t => t.Pictures).Where(p => p.Open.Length > 0).ToList();
            Check($"help pictures: a recipe that opens a part of the window (Facts, the attachments, the planner's Beyond names: {string.Join(", ", opening.Select(p => p.Name))}) has it closed after: the planner shut, the attachments off, the left edge as it was",
                opening.Select(p => p.Open).Distinct().Count() == HelpTopics.Opens.Length && !_planOpen && !_attachmentsOn && _centreColumn.Visible && _rightDock.Visible && _helpLeftWas == null && _helpPinned == null && _helpFactsWas == null);

            // ---- Sections: a plane through the scan, the part on one side of it left undrawn.
            PopupMenu sectionMenu = _displayMenus[0].Section;
            RefreshDisplayMenus();
            Check("slice: none is on until asked, nothing of it is on the view, and the Display menu offers one",
                _section == null && !_sectionBox.Visible && !_sectionHandle.Visible && _displayMenus[0].Menu.GetItemIndex(DisplaySubSection) == _displayMenus[0].Menu.GetItemIndex(DisplayLoupe) + 1
                && sectionMenu.GetItemIndex(SectionAcross) >= 0 && sectionMenu.IsItemDisabled(sectionMenu.GetItemIndex(SectionFlip)) && sectionMenu.IsItemDisabled(sectionMenu.GetItemIndex(SectionRemove)));
            Check("slice: the named planes are offered for a scan whose views are set up", ViewsAreSetUp && !sectionMenu.IsItemDisabled(sectionMenu.GetItemIndex(SectionTransverse))
                && !sectionMenu.IsItemDisabled(sectionMenu.GetItemIndex(SectionCoronal)) && sectionMenu.GetItemIndex(SectionNeedsViews) < 0);
            UseDirectionsOf(null, Side.Midline);
            RefreshDisplayMenus();
            Check("slice: for a scan not set up they are greyed and the menu says why; a plane across the scan's length needs no set-up",
                sectionMenu.IsItemDisabled(sectionMenu.GetItemIndex(SectionTransverse)) && sectionMenu.IsItemDisabled(sectionMenu.GetItemIndex(SectionSagittal))
                && sectionMenu.GetItemIndex(SectionNeedsViews) >= 0 && !sectionMenu.IsItemDisabled(sectionMenu.GetItemIndex(SectionAcross)) && !sectionMenu.IsItemDisabled(sectionMenu.GetItemIndex(SectionFacing)));
            RefreshViews(goHome: false);
            bool pickedWhole = TryPick(Screen(0f, 0f), out Vector3 nearPole, out _);

            MenuChosen(SectionAcross);
            await SectionLaid();
            double wholeDisc = Mathf.Pi * 900.0, wholeRound = Mathf.Tau * 30.0;
            Check($"slice: a plane across the length is laid through the middle of the scan ({SectionShare * 100:0.0} % of the way along)",
                _section is { Kind: SectionKind.AcrossLength } && Mathf.Abs((float)SectionShare - 0.5f) < 1e-6f && _cutter != null);
            Check("slice: every part of the scan is drawn by a copy of its material that leaves the cut-away part undrawn, and the scan's own material is untouched",
                SurfacesAreClipped && _meshes[0].MaterialOverride != asScanned && _meshes[0].GetMeta(AsScannedMark).As<Material>() == asScanned);
            Check("slice: the cut is filled by a part of its own, the outline is a part of its own, and neither can be mistaken for the scan",
                AidsDrawn(InsideName) == _meshes.Count && _outlineNode is { Visible: true } && _outlineNode.HasMeta(DrawnAidMark) && _outlineNode.Mesh != null && _outlineNode.GetParent() == _subject);
            Check($"slice: the outline through the middle of a ball of radius 30 is its great circle (round {_outline!.Perimeter:0.0} of {wholeRound:0.0}, area {_outline.Area:0} of {wholeDisc:0}, breadths {_outline.GreatestBreadth:0.00} and {_outline.LeastBreadth:0.00})",
                _outline.Closed && _outline.Pieces == 1 && _outline.Hollows == 0 && Mathf.Abs((float)(_outline.Perimeter / wholeRound) - 1f) < 0.01f && Mathf.Abs((float)(_outline.Area / wholeDisc) - 1f) < 0.01f
                && Mathf.Abs((float)_outline.GreatestBreadth - 60f) < 0.3f && Mathf.Abs((float)_outline.LeastBreadth - 60f) < 0.6f);
            Check("slice: while it is on, the view shows its slider, its place and its figures, and the state line names it",
                _sectionBox.Visible && _sectionBox.IsVisibleInTree() && _sectionHandle.Visible && Mathf.Abs((float)_sectionSlider.Value - 50f) < 0.01f && _sectionPlace.Text.StartsWith("50.0 %")
                && _sectionFigures.Text.Contains("Round the outside") && _sectionFigures.Text.Contains("Outer outline only") && StateLineNow().SequenceEqual(new[] { "Slice: across the length" }) && !DisplayIsAsStarted);

            // Figures where some of the lines cut close and some do not: a small block beside an open square.
            {
                float[] corners =
                {
                    0, 0, 0, 1, 0, 0, 1, 1, 0, 0, 1, 0, 0, 0, 1, 1, 0, 1, 1, 1, 1, 0, 1, 1,
                    3, 0, 0, 4, 0, 0, 4, 1, 0, 3, 1, 0,
                };
                int[] corner =
                {
                    0, 3, 2, 0, 2, 1, 4, 5, 6, 4, 6, 7, 0, 1, 5, 0, 5, 4, 2, 3, 7, 2, 7, 6, 1, 2, 6, 1, 6, 5, 3, 0, 4, 3, 4, 7,
                    8, 9, 10, 8, 10, 11,
                };
                SectionOutline asCut = _outline!;
                string wholeFigures = _sectionFigures.Text;
                _outline = new SectionCutter(corners, corner).Cut(new double[] { 0, 1, 0 }, 0.5);
                RefreshSectionFigures();
                string partFigures = _sectionFigures.Text, partCopied = SectionFiguresText(forClipboard: true);
                _outline = asCut;
                RefreshSectionFigures();
                Check($"slice: where one line closes and one does not, the figures of the closed outline are given under a warning, on the view and in the copy ({partFigures.Replace("\n", " | ")})",
                    partFigures.Contains("1 line does not close") && partFigures.Contains("closed outlines only") && partFigures.Contains("Area of bone: " + Measure.ShowArea(1)) && partFigures.Contains("Round the outside: " + Measure.Show(4))
                    && partFigures.Contains("Open lines: " + Measure.Show(1) + " of " + Measure.Show(5)) && !partFigures.Contains("no area")
                    && partCopied.Contains("Place: ") && partCopied.Contains("1 line does not close") && partCopied.Contains("Area of bone")
                    && _sectionFigures.Text == wholeFigures && !wholeFigures.Contains("does not close"));
            }
            await Snapshot("section-01-across-the-length");

            MenuChosen(SectionTransverse);
            await SectionLaid();
            ModelOrientation ballSetUp = _sectionOrientation!;
            Vector3 towardViewer = TowardViewerInModel();
            double[] faceNow = _section!.FaceDirection;
            Check("slice: a transverse plane lies square to the scan's top-to-bottom line, with the cut face turned toward the viewer",
                _section.Kind == SectionKind.Transverse && Mathf.Abs((float)(_section.Axis[0] * ballSetUp.Superior[0] + _section.Axis[1] * ballSetUp.Superior[1] + _section.Axis[2] * ballSetUp.Superior[2]) - 1f) < 1e-6f
                && faceNow[0] * towardViewer.X + faceNow[1] * towardViewer.Y + faceNow[2] * towardViewer.Z >= 0 && StateLineNow().SequenceEqual(new[] { "Slice: transverse" }));
            MenuChosen(SectionSagittal);
            await SectionLaid();
            Check("slice: sagittal and coronal lie square to the side-to-side and the front-to-back lines",
                _section!.Kind == SectionKind.Sagittal && Mathf.Abs((float)(_section.Axis[0] * ballSetUp.Right[0] + _section.Axis[1] * ballSetUp.Right[1] + _section.Axis[2] * ballSetUp.Right[2]) - 1f) < 1e-6f);
            MenuChosen(SectionTransverse);
            await SectionLaid();

            // Moving it: the stops, the slider, a typed place.
            MenuChosen(SectionMove20);
            await SectionLaid();
            double ringAt20 = Mathf.Pi * (900.0 - 18.0 * 18.0);
            Check($"slice: moved to 20 % of the length, the outline is the smaller circle there (area {_outline!.Area:0} of {ringAt20:0})",
                Mathf.Abs((float)SectionShare - 0.2f) < 1e-3f && Mathf.Abs((float)(_outline.Area / ringAt20) - 1f) < 0.02f && Mathf.Abs((float)_sectionSlider.Value - 20f) < 0.11f && _sectionPlace.Text.StartsWith("20.0 %"));
            _sectionSlider.Value = 65;
            await SectionLaid();
            Check("slice: the slider moves the plane", Mathf.Abs((float)SectionShare - 0.65f) < 1e-3f && _sectionPlace.Text.StartsWith("65.0 %"));
            StartTypingSectionPlace();
            bool typing = _sectionType.Visible && !_sectionPlace.Visible;
            FinishTypingSectionPlace("35 %");
            Check("slice: its place can be typed as a share of the length", typing && !_sectionType.Visible && _sectionPlace.Visible && Mathf.Abs((float)SectionShare - 0.35f) < 1e-3f);
            (double lowEnd, double highEnd) = _sectionExtent;
            Check($"slice: or as a distance from the end, in the unit shown (the ball reaches {highEnd - lowEnd:0.0} along this line)",
                TypedSectionPlace("12 mm") is { } twelve && Mathf.Abs((float)(twelve - lowEnd) - 12f) < 1e-4f && TypedSectionPlace("1 in") is { } inch && Mathf.Abs((float)(inch - lowEnd) - 25.4f) < 1e-3f
                && TypedSectionPlace("50%") is { } half && Mathf.Abs((float)(half - (lowEnd + highEnd) / 2)) < 1e-4f && TypedSectionPlace("a little further") == null);
            StartTypingSectionPlace();
            FinishTypingSectionPlace(null);
            Check("slice: leaving the typing with Escape leaves the plane where it was", Mathf.Abs((float)SectionShare - 0.35f) < 1e-3f);
            MoveSectionTo(highEnd + 500);
            Check("slice: it cannot be moved off the end of the scan", Mathf.Abs((float)SectionShare - 1f) < 1e-9f);
            MenuChosen(SectionMove50);
            await SectionLaid();

            // Flipping keeps the other side, at the same place.
            bool keptBefore = _section!.KeepBeyond;
            MenuChosen(SectionFlip);
            await SectionLaid();
            Check("slice: flipping keeps the other side, at the same place, with the same outline",
                _section!.KeepBeyond != keptBefore && Mathf.Abs((float)SectionShare - 0.5f) < 1e-6f && Mathf.Abs((float)(_outline!.Area / wholeDisc) - 1f) < 0.01f);
            MenuChosen(SectionFlip);

            // Clicks: the part cut away is not there, and the cut face is not bone.
            MenuChosen(SectionFacing);
            await SectionLaid();
            Check("slice: a plane facing the view is flat to the screen, through the point the view turns about",
                _section!.Kind == SectionKind.FacingView && !_section.KeepBeyond && new Vector3((float)_section.Axis[0], (float)_section.Axis[1], (float)_section.Axis[2]).Dot(TowardViewerInModel()) > 0.9999f
                && Mathf.Abs((float)SectionShare - 0.5f) < 0.01f);
            MoveSectionToShare(0.75);
            await SectionLaid();
            await Snapshot("section-02-facing-the-view");
            bool onFace = TryPick(Screen(0f, 0f), out _, out _), throughFace = TryPickSurface(Screen(0f, 0f), out _, out _);
            bool behindCut = TryPick(Screen(70f, 0f), out Vector3 keptSpot, out _), inCutAway = TryPick(Screen(55f, 0f), out _, out _);
            Vector3 keptInModel = _subject!.GlobalTransform.AffineInverse() * keptSpot;
            Check("slice: a click on the cut face lands on nothing: it is not bone", pickedWhole && nearPole.Length() > 29f && !onFace && !throughFace && !inCutAway);
            Check($"slice: a click beside the cut lands on the bone that is drawn ({keptSpot.Length():0.0} from the middle)",
                behindCut && keptSpot.Length() > 29f && !_section!.CutsAway(keptInModel.X, keptInModel.Y, keptInModel.Z));
            MenuChosen(SectionFlip);
            await SectionLaid();
            bool nearSideNow = TryPick(Screen(0f, 0f), out Vector3 nearAgain, out _), farSideGone = TryPick(Screen(70f, 0f), out _, out _);
            Check("slice: flipped, the near part can be clicked and the part behind the plane cannot", nearSideNow && nearAgain.DistanceTo(nearPole) < 0.01f && !farSideGone);
            MenuChosen(SectionFlip);

            // The handle: the arrow moves the plane, an edge tilts it, and nowhere else does it take the pointer.
            MenuChosen(SectionTransverse);
            await SectionLaid();
            bool arrowSeen = _sectionHandle.Arrow(out Vector2 arrowFrom, out Vector2 arrowTo, out bool arrowEndOn);
            Vector2 onArrow = _sectionHandle.GlobalPosition + (arrowFrom + arrowTo) * 0.5f;
            Check("slice: the handle's arrow lies across the view when the plane is seen edge on, and its frame is round the outline",
                arrowSeen && !arrowEndOn && arrowFrom.DistanceTo(arrowTo) > 40f && _sectionHandle.Corners(out _) && _sectionHandle.Half > 30f && _sectionHandle.Half < 45f
                && _sectionHandle.PartAt((arrowFrom + arrowTo) * 0.5f) == -1 && _sectionHandle._HasPoint((arrowFrom + arrowTo) * 0.5f) && !_sectionHandle._HasPoint(arrowFrom + new Vector2(90f, 90f)));
            Quaternion turnBeforeHandle = _rig.Orientation;
            double atBeforeHandle = _section!.At;
            Vector2 alongArrow = (arrowTo - arrowFrom).Normalized();
            _sectionHandle._GuiInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = (arrowFrom + arrowTo) * 0.5f, ButtonMask = MouseButtonMask.Left });
            bool holding = _sectionHandle.IsDragging;
            for (int stride = 1; stride <= 6; stride++)
                _sectionHandle._GuiInput(new InputEventMouseMotion { Position = (arrowFrom + arrowTo) * 0.5f + alongArrow * (5f * stride), Relative = alongArrow * 5f, ButtonMask = MouseButtonMask.Left });
            float pixelsForTen = (_rig.Camera.UnprojectPosition(_sectionHandle.Centre + _sectionHandle.Face * 10f) - _rig.Camera.UnprojectPosition(_sectionHandle.Centre)).Length();
            _sectionHandle._GuiInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = (arrowFrom + arrowTo) * 0.5f + alongArrow * 30f });
            await SectionLaid();
            double movedBy = (_section!.At - atBeforeHandle) * (_section.KeepBeyond ? -1 : 1);
            Check($"slice: dragging the arrow 30 pixels moves the plane with the pointer, the way the arrow points ({movedBy:0.00} mm; 10 mm is {pixelsForTen:0.0} pixels here), and does not turn the model",
                holding && !_sectionHandle.IsDragging && movedBy > 0 && Mathf.Abs((float)movedBy * pixelsForTen / 10f - 30f) < 3f && _rig.Orientation.AngleTo(turnBeforeHandle) < 1e-5f
                && _section.Kind == SectionKind.Transverse && Mathf.Abs((float)_sectionSlider.Value - (float)SectionShare * 100f) < 0.11f);
            await Snapshot("section-03-moved-by-the-arrow");
            // A press of the real button, pushed through the window: on the arrow it is the handle's, and the view does not turn.
            Vector2 pressOnArrow = onArrow + alongArrow * 30f;
            GetViewport().PushInput(new InputEventMouseMotion { Position = pressOnArrow, GlobalPosition = pressOnArrow }, inLocalCoords: true);
            GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = pressOnArrow, GlobalPosition = pressOnArrow, ButtonMask = MouseButtonMask.Left }, inLocalCoords: true);
            bool tookThePress = _sectionHandle.IsDragging;
            double atBeforePush = _section.At;
            GetViewport().PushInput(new InputEventMouseMotion { Position = pressOnArrow + alongArrow * 12f, GlobalPosition = pressOnArrow + alongArrow * 12f, Relative = alongArrow * 12f, ButtonMask = MouseButtonMask.Left }, inLocalCoords: true);
            GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = pressOnArrow + alongArrow * 12f, GlobalPosition = pressOnArrow + alongArrow * 12f }, inLocalCoords: true);
            await SectionLaid();
            Check("slice: a real press on the arrow is the handle's: the plane follows the pointer and the model is not turned",
                tookThePress && !_sectionHandle.IsDragging && (_section!.At - atBeforePush) * (_section.KeepBeyond ? -1 : 1) > 0 && _rig.Orientation.AngleTo(turnBeforeHandle) < 1e-5f);
            // Beside the handle the press is the view's, as ever: it turns the model.
            Vector2 besideHandle = pressOnArrow + new Vector2(120f, 70f);
            bool bareThere = !_sectionHandle._HasPoint(besideHandle - _sectionHandle.GlobalPosition);
            GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = besideHandle, GlobalPosition = besideHandle, ButtonMask = MouseButtonMask.Left }, inLocalCoords: true);
            bool notTheHandles = !_sectionHandle.IsDragging;
            GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = besideHandle, GlobalPosition = besideHandle }, inLocalCoords: true);
            await Frames(2);
            Check("slice: a press beside the handle is not the handle's", bareThere && notTheHandles);
            // That press was a tap on the bone, which chooses it: put the choice back.
            Select(null);

            Vector3 middleBeforeTilt = _sectionHandle.Centre;
            double[] axisBeforeTilt = _section.Axis;
            _sectionHandle.Hold(1);
            _sectionHandle.Drag(alongArrow * 25f);
            _sectionHandle.Hold(0);
            await SectionLaid();
            double tiltedBy = Mathf.RadToDeg(Mathf.Acos(Mathf.Clamp((float)(axisBeforeTilt[0] * _section!.Axis[0] + axisBeforeTilt[1] * _section.Axis[1] + axisBeforeTilt[2] * _section.Axis[2]), -1f, 1f)));
            Vector3 middleInModel = _subject.GlobalTransform.AffineInverse() * middleBeforeTilt;
            Check($"slice: dragging an edge of the frame tilts the plane about its middle ({tiltedBy:0.0} degrees), and it is then a free plane",
                tiltedBy > 2 && tiltedBy < 40 && _section.Kind == SectionKind.Free && Mathf.Abs((float)_section.Beyond(middleInModel.X, middleInModel.Y, middleInModel.Z)) < 0.01f
                && StateLineNow().SequenceEqual(new[] { "Slice: free plane" }) && _outline!.Closed);
            await Snapshot("section-04-tilted");

            // The ticks: the fill and the outline.
            MenuChosen(SectionFillTick);
            Check("slice: the fill can be left off, and the scan is then seen as the shell it is", !_sectionFill && AidsDrawn(InsideName) == 0 && _section != null);
            MenuChosen(DisplayInside);
            Check("slice: with the fill off, the inside tint still shows the faces that look away", AidsDrawn(InsideName) == _meshes.Count);
            MenuChosen(DisplayInside);
            MenuChosen(SectionFillTick);
            MenuChosen(SectionOutlineTick);
            Check("slice: the outline can be hidden; the figures stay", _sectionFill && AidsDrawn(InsideName) == _meshes.Count && !_sectionOutlineShown && _outlineNode is { Visible: false } && _sectionFigures.Text.Contains("Area of bone"));
            MenuChosen(SectionOutlineTick);

            // With the other ways of drawing.
            MenuChosen(DisplaySeeThrough);
            MenuChosen(DisplayTriangles);
            await Frames(2);
            Check("slice: see-through and the triangles are cut by the same plane, and the cut face stays solid",
                _section != null && _meshes.All(m => m.MaterialOverride == _seeThrough) && AidsDrawn(TrianglesName) == _meshes.Count && AidsDrawn(InsideName) == _meshes.Count
                && _seeThrough!.Shader.Code.Contains("bones_cut_away") && _triangleLines!.Shader.Code.Contains("bones_cut_away"));
            await Snapshot("section-05-see-through");
            MenuChosen(DisplayTriangles);
            MenuChosen(DisplayPlain);
            Check("slice: plain bone is cut too", SurfacesAreClipped && _meshes.All(m => m.MaterialOverride is ShaderMaterial sm && sm != _seeThrough));
            MenuChosen(DisplayAsScanned);

            // ---- Slabs and boxes: a slice behind the cut face, or that slice closed at its sides.
            MenuChosen(SectionTransverse);
            await SectionLaid();
            MenuChosen(SectionMove50);
            await SectionLaid();
            RefreshDisplayMenus();
            Check("slab: the slice's menu offers a slab and a box, and has nothing to type while the slice is a plane",
                sectionMenu.GetItemIndex(SectionSlabTick) >= 0 && !sectionMenu.IsItemChecked(sectionMenu.GetItemIndex(SectionSlabTick)) && !sectionMenu.IsItemDisabled(sectionMenu.GetItemIndex(SectionBoxTick))
                && sectionMenu.IsItemDisabled(sectionMenu.GetItemIndex(SectionTypeSize)) && !_sectionSize.Visible && CapsShown == 0);
            string outlineFolder = Path.Combine(Path.GetTempPath(), "bones-outline-" + Time.GetTicksUsec());
            Directory.CreateDirectory(outlineFolder);
            int outlinePoints = _outline!.Loops.Sum(l => l.PointCount);
            bool svgSaved = SaveSectionOutline(Path.Combine(outlineFolder, "ball"));
            string svgNotice = _lastNotice;
            string svgFile = Path.Combine(outlineFolder, "ball.svg");
            string svgText = File.Exists(svgFile) ? File.ReadAllText(svgFile) : "";
            bool csvSaved = SaveSectionOutline(Path.Combine(outlineFolder, "ball.csv"));
            string[] csvRows = File.Exists(Path.Combine(outlineFolder, "ball.csv")) ? File.ReadAllLines(Path.Combine(outlineFolder, "ball.csv")) : System.Array.Empty<string>();
            System.Xml.Linq.XDocument? svgRead = null;
            try { svgRead = System.Xml.Linq.XDocument.Parse(svgText); } catch (System.Xml.XmlException) { }
            Check($"outline: the slice's menu saves its outline; with no ending it is a drawing at true size, with its figures under it ({outlinePoints} points)",
                !sectionMenu.IsItemDisabled(sectionMenu.GetItemIndex(SectionSaveOutline)) && svgSaved && svgRead?.Root?.Name.LocalName == "svg"
                && svgText.Contains("<path id=\"bone\"") && svgText.Contains("Slice: transverse") && svgText.Contains("Round the outside") && svgText.Contains("mm\" height=")
                && svgNotice.Contains("ball.svg") && svgNotice.Contains("true size"));
            Check("outline: or its points, one row each, in millimetres",
                csvSaved && csvRows.Length == outlinePoints + 1 && csvRows[0].StartsWith("line,kind,point,x_mm") && csvRows.Skip(1).All(r => r.StartsWith("1,outside,")) && _lastNotice.Contains("ball.csv"));
            bool dxfSaved = SaveSectionOutline(Path.Combine(outlineFolder, "ball.dxf"));
            string dxfText = File.Exists(Path.Combine(outlineFolder, "ball.dxf")) ? File.ReadAllText(Path.Combine(outlineFolder, "ball.dxf")) : "";
            Check("outline (V-52): or a drawing for CAD programs (DXF, the R12 kind), in millimetres, with its caption",
                dxfSaved && dxfText.Contains("\nAC1009\n") && dxfText.Contains("\nBONE_OUTSIDE\n") && dxfText.Contains("\nCAPTION\n") && dxfText.TrimEnd().EndsWith("EOF")
                && _lastNotice.Contains("ball.dxf") && _lastNotice.Contains("CAD"));
            // The scan's points as landmarks (V-52): a Slicer markups file, or a table.
            int ballPoints = Bones.Core.LandmarkExport.PointsOf(_modelPanel.AllAnnotations()).Count;
            _bar.FillAll();
            bool landmarkLine = _bar.LinesOf(MenuThisScan).Single(l => l.Id == BarSaveLandmarks) is { Disabled: false } landmarkItem && landmarkItem.Tip.Contains($"{ballPoints} point");
            bool fcsvSaved = SaveLandmarks(Path.Combine(outlineFolder, "ball-landmarks"));
            string[] fcsvRows = File.Exists(Path.Combine(outlineFolder, "ball-landmarks.fcsv")) ? File.ReadAllLines(Path.Combine(outlineFolder, "ball-landmarks.fcsv")) : System.Array.Empty<string>();
            bool landmarkTable = SaveLandmarks(Path.Combine(outlineFolder, "ball-landmarks.csv"));
            string[] landmarkRows = File.Exists(Path.Combine(outlineFolder, "ball-landmarks.csv")) ? File.ReadAllLines(Path.Combine(outlineFolder, "ball-landmarks.csv")) : System.Array.Empty<string>();
            Check($"landmarks (V-52): This scan › Save the points as landmarks… writes the scan's {ballPoints} points as a Slicer markups file (.fcsv added when there is no ending) or a table, one row each",
                ballPoints > 0 && landmarkLine && fcsvSaved && fcsvRows.Length == ballPoints + 3 && fcsvRows[1] == "# CoordinateSystem = RAS" && fcsvRows.Skip(3).All(r => r.Split(',').Length == 14)
                && landmarkTable && landmarkRows.Length == ballPoints + 1 && landmarkRows[0].StartsWith("number,name,x_mm") && _lastNotice.Contains("ball-landmarks.csv"));
            bool nowhere = SaveSectionOutline(Path.Combine(outlineFolder, "no-such-folder", "ball.svg"));
            Check("outline: a file that cannot be written is said so, and nothing is claimed saved", !nowhere && _lastNotice.StartsWith("The outline could not be saved."));
            Vector2 OnBall(double level, double sideways = 0)
            {
                SectionPlane now = _section!;
                Vector3 axis = new((float)now.Axis[0], (float)now.Axis[1], (float)now.Axis[2]);
                Vector3 toward = (_subject!.GlobalTransform.Basis.Inverse() * _rig.Camera.GlobalBasis.Z).Normalized();
                Vector3 w = (toward - axis * axis.Dot(toward)).Normalized();
                Vector3 side = axis.Cross(w).Normalized();
                float depth = Mathf.Sqrt(Mathf.Max(900f - (float)(level * level + sideways * sideways), 0f));
                return _rig.Camera.UnprojectPosition(_subject.GlobalTransform * (axis * (float)level + side * (float)sideways + w * depth));
            }
            MenuChosen(SectionSlabTick);
            await SectionLaid();
            SectionPlane slabMade = _section!;
            double slabReach = _sectionExtent.High - _sectionExtent.Low;
            RefreshDisplayMenus();
            Check($"slab: made, it is a twentieth of the scan's reach thick ({slabMade.Thickness:0.00}: {slabMade.Thickness / slabReach * 100:0.0} % of {slabReach:0.0}), its cut face where the plane was, with its thickness shown, a far frame on the view, and a cap on each face",
                slabMade.IsSlab && !slabMade.IsBox && Mathf.Abs((float)(slabMade.Thickness / slabReach) - 0.05f) < 1e-4f && Mathf.Abs((float)SectionShare - 0.5f) < 1e-6f
                && _sectionSize.Visible && _sectionSize.Text.StartsWith("Ends ") && Mathf.Abs(_sectionHandle.Depth - (float)slabMade.Thickness) < 0.01f && _sectionHandle.FarCorners(out _)
                && CapsShown == 2 && sectionMenu.IsItemChecked(sectionMenu.GetItemIndex(SectionSlabTick)) && !sectionMenu.IsItemDisabled(sectionMenu.GetItemIndex(SectionTypeSize)));
            Check("slab: the state line and the figures name it, the figures are of its cut face, and the cut is no longer filled through the plane",
                StateLineNow().SequenceEqual(new[] { "Slice: transverse, two ends" }) && _sectionFigures.Text.Contains("Ends ") && _sectionFigures.Text.Contains("Area of bone")
                && _sectionFillMaterial != null && !_sectionFillMaterial.GetShaderParameter("fill_cut").AsBool() && _outlineNode is { Visible: true });
            (double slabLow, double slabHigh) = slabMade.AlongAxis;
            bool inSlab = TryPick(OnBall((slabLow + slabHigh) / 2), out Vector3 slabSpot, out _);
            Vector3 slabSpotInModel = _subject!.GlobalTransform.AffineInverse() * slabSpot;
            bool overSlab = TryPick(OnBall(slabHigh + 4), out _, out _), underSlab = TryPick(OnBall(slabLow - 4), out _, out _);
            Check("slab: a click on the bone inside the slab lands on it; above it and below it the bone is not there",
                inSlab && slabMade.Outside(slabSpotInModel.X, slabSpotInModel.Y, slabSpotInModel.Z) <= 1e-3 && !overSlab && !underSlab);
            MenuChosen(SectionFlip);
            await SectionLaid();
            SectionPlane slabFlipped = _section!;
            Check("slab: flipped, it keeps the same slice, its other face now the cut face",
                slabFlipped.KeepBeyond != slabMade.KeepBeyond && slabFlipped.AlongAxis == slabMade.AlongAxis && Mathf.Abs((float)System.Math.Abs(slabFlipped.At - slabMade.At) - (float)slabMade.Thickness) < 1e-5f
                && CapsShown == 2 && TryPick(OnBall((slabLow + slabHigh) / 2), out _, out _) && !TryPick(OnBall(slabHigh + 4), out _, out _));
            MenuChosen(SectionFlip);
            await SectionLaid();
            bool sixRead = TakeTypedSectionSize("6 mm");
            double sixThick = _section!.Thickness;
            bool shareRead = TakeTypedSectionSize("10 %");
            double shareThick = _section!.Thickness;
            bool nonsense = TakeTypedSectionSize("thick") || TakeTypedSectionSize("30 x 20 x 10") || TakeTypedSectionSize("-2");
            Check($"slab: its thickness can be typed, in the unit shown or as a share of the reach ({sixThick:0.00}, {shareThick:0.00}); anything else is left alone",
                sixRead && Mathf.Abs((float)sixThick - 6f) < 1e-4f && shareRead && Mathf.Abs((float)(shareThick - slabReach * 0.1)) < 1e-4f && !nonsense && _section.Thickness == shareThick && _section.At == slabMade.At);
            await SectionLaid();
            bool farSeen = _sectionHandle.FarCorners(out Vector2[] farFrame);
            Vector2 onFar = (farFrame[0] + farFrame[1]) * 0.5f;
            int farPart = _sectionHandle.PartAt(onFar);
            _sectionHandle.Arrow(out Vector2 slabArrowFrom, out Vector2 slabArrowTo, out _);
            Vector2 slabArrowWay = (slabArrowTo - slabArrowFrom).Normalized();
            double thickBefore = _section.Thickness;
            _sectionHandle.Hold(5);
            _sectionHandle.Drag(-slabArrowWay * 20f);
            _sectionHandle.Hold(0);
            await SectionLaid();
            Check($"slab: its far frame can be taken hold of, and dragged away from the cut face it makes the slab thicker ({thickBefore:0.00} to {_section!.Thickness:0.00}), the cut face staying put",
                farSeen && farPart == 5 && _section.Thickness > thickBefore + 1 && _section.At == slabMade.At && !_sectionHandle.IsDragging);
            await Snapshot("section-06-slab");

            double slabThickNow = _section.Thickness;
            MenuChosen(SectionBoxTick);
            await SectionLaid();
            SectionPlane boxMade = _section!;
            double[] boxAcross = boxMade.Across ?? new double[3];
            RefreshDisplayMenus();
            Check($"box: made from the slab, its depth the slab's, half the scan's breadth each way across ({boxMade.AcrossHigh - boxMade.AcrossLow:0.0} by {boxMade.UpHigh - boxMade.UpLow:0.0}), square to the plane",
                boxMade.IsBox && boxMade.Thickness == slabThickNow && boxMade.At == slabMade.At && Mathf.Abs((float)(boxMade.AcrossHigh - boxMade.AcrossLow) - 30f) < 0.5f && Mathf.Abs((float)(boxMade.UpHigh - boxMade.UpLow) - 30f) < 0.5f
                && Mathf.Abs((float)(boxAcross[0] * boxMade.Axis[0] + boxAcross[1] * boxMade.Axis[1] + boxAcross[2] * boxMade.Axis[2])) < 1e-6f && _sectionHandle.IsBox
                && sectionMenu.IsItemChecked(sectionMenu.GetItemIndex(SectionBoxTick)) && sectionMenu.IsItemChecked(sectionMenu.GetItemIndex(SectionSlabTick)));
            Check("outline: a box has none to save", sectionMenu.IsItemDisabled(sectionMenu.GetItemIndex(SectionSaveOutline)) && !SaveSectionOutline(Path.Combine(outlineFolder, "box.svg"))
                && !File.Exists(Path.Combine(outlineFolder, "box.svg")));
            Directory.Delete(outlineFolder, true);
            Check("box: wholly inside the ball, each of its six faces is capped; its outline is not drawn, and its figures say why there are none",
                CapsShown == 6 && _outlineNode is { Visible: false } && _sectionSize.Text.StartsWith("Box ") && _sectionFigures.Text.Contains("The figures are of a plane")
                && StateLineNow().SequenceEqual(new[] { "Slice: transverse, box" }));
            bool onBoxFace = TryPick(OnBall((boxMade.AlongAxis.Low + boxMade.AlongAxis.High) / 2), out _, out _);
            Check("box: a click on a face of the box where it lies in bone lands on nothing: it is the cut", !onBoxFace);
            bool sizeRead = TakeTypedSectionSize("70 x 30 x 12 mm");
            await SectionLaid();
            SectionPlane boxWide = _section!;
            (double boxLow, double boxHigh) = boxWide.AlongAxis;
            bool inBox = TryPick(OnBall((boxLow + boxHigh) / 2), out Vector3 sectionBoxHit, out _);
            Vector3 sectionBoxHitModel = _subject.GlobalTransform.AffineInverse() * sectionBoxHit;
            bool besideBox = TryPick(OnBall((boxLow + boxHigh) / 2, 20), out _, out _), overBox = TryPick(OnBall(boxHigh + 4), out _, out _);
            Check($"box: its size can be typed across × up × deep; made wider than the ball, the bone inside it can be clicked, and beside it and above it the bone is not there ({CapsShown} caps)",
                sizeRead && Mathf.Abs((float)(boxWide.AcrossHigh - boxWide.AcrossLow) - 70f) < 1e-3f && Mathf.Abs((float)(boxWide.UpHigh - boxWide.UpLow) - 30f) < 1e-3f && Mathf.Abs((float)boxWide.Thickness - 12f) < 1e-3f
                && inBox && boxWide.Outside(sectionBoxHitModel.X, sectionBoxHitModel.Y, sectionBoxHitModel.Z) <= 1e-3 && !besideBox && !overBox && CapsShown == 4);
            Vector3 upEdge = _sectionHandle.Centre + _sectionHandle.V * _sectionHandle.HalfV;
            Vector2 upOnScreen = (_rig.Camera.UnprojectPosition(upEdge + _sectionHandle.V * 5f) - _rig.Camera.UnprojectPosition(upEdge)).Normalized();
            double upHighBefore = boxWide.UpHigh, upLowBefore = boxWide.UpLow;
            _sectionHandle.Hold(3);
            _sectionHandle.Drag(upOnScreen * 15f);
            _sectionHandle.Hold(0);
            await SectionLaid();
            Check($"box: dragging a side of its frame outward moves that side out and leaves the others ({upHighBefore:0.00} to {_section!.UpHigh:0.00})",
                _section.UpHigh > upHighBefore + 0.5 && _section.UpLow == upLowBefore && _section.AcrossHigh == boxWide.AcrossHigh && _section.Thickness == boxWide.Thickness);
            string boxWord = SectionWord();
            Check("box: a bookmark keeps it whole", boxWord.Contains(";box;") && SectionPlane.FromWord(boxWord) is { } boxBack && boxBack.Equals(_section));
            Quaternion boxTurnBefore = _rig.Orientation;
            Quaternion boxTurned = (boxTurnBefore * new Quaternion(Vector3.Up, 0.6f) * new Quaternion(Vector3.Right, -0.45f)).Normalized();
            _rig.TurnBy(0.6f, -0.45f, 0f);
            for (int i = 0; i < 600 && _rig.Orientation.AngleTo(boxTurned) > 1e-4f; i++) await Frames(1);
            TakeTypedSectionSize("40 x 30 x 14");
            await SectionLaid();
            await Snapshot("section-07-box");
            Basis turnedBack = new(boxTurnBefore);
            _rig.LookFrom(turnedBack.Z, turnedBack.Y);
            for (int i = 0; i < 600 && _rig.Orientation.AngleTo(boxTurnBefore) > 1e-4f; i++) await Frames(1);
            Check("box: the view turned for a picture is turned back", _rig.Orientation.AngleTo(boxTurnBefore) < 1e-3f);

            MenuChosen(SectionBoxTick);
            await SectionLaid();
            Check("box: unticked, it is the slab it was made from: open at its sides, as thick, two caps, its outline drawn again",
                _section is { IsSlab: true, IsBox: false } && Mathf.Abs((float)_section.Thickness - 14f) < 1e-3f && CapsShown == 2 && _outlineNode is { Visible: true } && _sectionSize.Text.StartsWith("Ends "));
            MenuChosen(SectionSlabTick);
            await SectionLaid();
            Check("slab: unticked, it is the plane alone again: no caps, filled through the cut, no thickness shown",
                _section is { IsSlab: false } && CapsShown == 0 && _sectionFillMaterial!.GetShaderParameter("fill_cut").AsBool() && !_sectionSize.Visible && StateLineNow().SequenceEqual(new[] { "Slice: transverse" }));

            // A feature being placed keeps Escape and the clicks; the section stays.
            _modelPanel.StartPicking(AnnotationKind.Point);
            await Frames(2);
            bool handleStoodBack = !_sectionHandle.Interactive && !_sectionHandle._HasPoint((arrowFrom + arrowTo) * 0.5f);
            _modelPanel._UnhandledKeyInput(new InputEventKey { Keycode = Key.Escape, Pressed = true });
            await Frames(2);
            Check("slice: while a feature is being placed the handle takes no clicks, and Escape ends the placing, not the slice", handleStoodBack && !_modelPanel.IsPicking && _section != null && _sectionHandle.Interactive);

            // Taking it away: Escape, and the scan is as it was.
            _UnhandledKeyInput(new InputEventKey { Keycode = Key.Escape, Pressed = true });
            await Frames(2);
            Check("slice: Escape removes it, and the scan is drawn whole again by its own material with nothing left behind",
                _section == null && _meshes[0].MaterialOverride == asScanned && MarkedParts(_subject) == 0 && AidsDrawn(InsideName) == 0 && _outlineNode == null
                && !_sectionBox.Visible && !_sectionHandle.Visible && StateLineNow().Count == 0 && DisplayIsAsStarted);
            Check("slice: and every part of it can be clicked again", TryPick(Screen(0f, 0f), out Vector3 wholeAgain, out _) && wholeAgain.DistanceTo(nearPole) < 0.01f && TryPick(Screen(55f, 0f), out _, out _));
            MenuChosen(SectionAcross);
            await SectionLaid();
            PutBack("Slice: across the length");
            Check("slice: its word on the state line removes it too", _section == null && !_sectionBox.Visible);
            MenuChosen(SectionAcross);
            await SectionLaid();
            MenuChosen(DisplayReset);
            Check("slice: putting the display back takes the slice off", _section == null && DisplayIsAsStarted);

            // From a right-click on the bone: a section through that spot.
            Vector2 clickedAt = Screen(25f, 20f);
            TryPick(clickedAt, out Vector3 clickedSpot, out _);
            OpenModelMenu(clickedAt, clickedSpot);
            bool hereOffered = _bar.OpenSubOf(MenuModel, BarSubSection) && _bar.OpenSubMenu == MenuSectionHere && _sectionHere != null && _sectionHere.GetItemIndex(SectionHereTransverse) >= 0
                && _bar.LinesOf(MenuSectionHere).Any(l => l.Id == SectionHereTransverse);
            _bar.Close();
            MenuChosen(SectionHereTransverse);
            await SectionLaid();
            Vector3 clickedInModel = _subject.GlobalTransform.AffineInverse() * clickedSpot;
            Check("slice: a right-click on the bone offers a slice through that spot, and the plane passes through it",
                hereOffered && _section is { Kind: SectionKind.Transverse } && Mathf.Abs((float)_section.Beyond(clickedInModel.X, clickedInModel.Y, clickedInModel.Z)) < 0.01f);
            OpenSectionPopup(clickedAt);
            Check("slice: a right-click on the plane or its figures opens the slice's own menu",
                _sectionPopup.GetItemIndex(SectionFlip) == 0 && _sectionPopup.GetItemIndex(SectionRemove) == _sectionPopup.ItemCount - 1 && _sectionPopup.GetItemIndex(SectionTransverse) < 0);
            _sectionPopup.Hide();

            // ---- A section through three spots picked on the bone.
            SectionPlane beforeThree = _section!;
            Vector3 InModel(Vector3 world) => _subject!.GlobalTransform.AffineInverse() * world;
            RefreshDisplayMenus();
            Check("three points: the Display menu's Slice part offers a plane through three points",
                sectionMenu.GetItemIndex(SectionThreePoints) == sectionMenu.GetItemIndex(SectionFacing) + 1 && !sectionMenu.IsItemDisabled(sectionMenu.GetItemIndex(SectionThreePoints))
                && sectionMenu.GetItemText(sectionMenu.GetItemIndex(SectionThreePoints)) == "Through three points…");
            MenuChosen(SectionThreePoints);
            await Frames(2);
            Check("three points: choosing it asks for the first spot on the view, and the slice's handle takes no clicks meanwhile",
                PickingThreePoints && _threePoints!.Count == 0 && _toolHint.Visible && _toolHintText.Text.StartsWith("Slice through three points: click the first")
                && _toolHintText.Text.EndsWith("Escape cancels.") && !_sectionHandle.Interactive && _section == beforeThree);
            Vector2 spotA = Screen(-38f, -14f), spotB = Screen(38f, -14f), spotC = Screen(0f, -48f);
            _loupeHeldAt = spotB;
            await Frames(2);
            Check("three points: the magnifier shows while the spots are picked", _loupe.Visible && _loupeCamera!.UnprojectPosition(CastAtModel(spotB)["position"].AsVector3()).DistanceTo(new Vector2(_loupeView!.Size.X, _loupeView.Size.Y) * 0.5f) < 1f);
            _loupeHeldAt = null;
            TryPickSurface(spotA, out Vector3 modelA, out _);
            TryPickSurface(spotB, out Vector3 modelB, out _);
            TryPickSurface(spotC, out Vector3 modelC, out _);
            OnTap(spotA);
            OnTap(spotA);
            Check("three points: a click takes a spot; the same spot again is refused, and the view says why",
                _threePoints!.Count == 1 && _threePoints[0].DistanceTo(modelA) < 1e-4f && _toolHintText.Text.StartsWith("That spot is picked already") && _toolHintText.Text.Contains("click the second spot"));
            OnDoubleTap(spotB);
            await Frames(2);
            bool draftDrawn = _annotationLayer.FeatureNear((spotA + spotB) * 0.5f, _rig.Camera) == "draft";
            await Snapshot("section-07-three-points-picking");
            _UnhandledKeyInput(new InputEventKey { Keycode = Key.Backspace, Pressed = true });
            Check("three points: the spots picked are drawn joined as they are picked (the second click of a double-click is a spot too), and Backspace takes back the last",
                draftDrawn && _threePoints!.Count == 1 && _toolHintText.Text.Contains("click the second spot") && _toolHintText.Text.Contains("Backspace"));
            _UnhandledKeyInput(new InputEventKey { Keycode = Key.Escape, Pressed = true });
            await Frames(2);
            Check("three points: Escape stops the picking and leaves the slice that was on as it was",
                !PickingThreePoints && _section != null && _section.Equals(beforeThree) && !_toolHint.Visible && _sectionHandle.Interactive
                && _annotationLayer.FeatureNear(spotA, _rig.Camera) != "draft");
            MenuChosen(SectionThreePoints);
            foreach (Vector2 spot in new[] { spotA, spotB, spotC }) OnTap(spot);
            await SectionLaid();
            SectionPlane? byThree = _section;
            double threeAt = byThree?.At ?? 0, threeDisc = Mathf.Pi * (900.0 - threeAt * threeAt);
            Check("three points: the third spot lays the plane through all three, of its own kind, its cut face toward the viewer, and the picking ends",
                byThree is { Kind: SectionKind.ThreePoints, IsSlab: false } && !PickingThreePoints && !_toolHint.Visible
                && new[] { modelA, modelB, modelC }.All(p => Mathf.Abs((float)byThree.Beyond(p.X, p.Y, p.Z)) < 1e-3f)
                && new Vector3((float)byThree.FaceDirection[0], (float)byThree.FaceDirection[1], (float)byThree.FaceDirection[2]).Dot(TowardViewerInModel()) > 0f
                && StateLineNow().SequenceEqual(new[] { "Slice: by three points" }));
            Check($"three points: its outline on the ball is the circle the plane cuts there (area {_outline?.Area:0} of {threeDisc:0}), with its figures, and the menu marks it",
                _outline is { Closed: true, Pieces: 1 } && Mathf.Abs((float)(_outline.Area / threeDisc) - 1f) < 0.015f && _sectionFigures.Text.Contains("Area of bone")
                && sectionMenu.IsItemChecked(sectionMenu.GetItemIndex(SectionThreePoints)) && !sectionMenu.IsItemChecked(sectionMenu.GetItemIndex(SectionTransverse)));
            await Snapshot("section-08-three-points-laid");
            MenuChosen(SectionSlabTick);
            await SectionLaid();
            Check("three points: like any slice it can be made a slab, and keeps its kind",
                _section is { Kind: SectionKind.ThreePoints, IsSlab: true } && StateLineNow().SequenceEqual(new[] { "Slice: by three points, two ends" }));
            MenuChosen(SectionSlabTick);
            await SectionLaid();

            // From a right-click on the bone: that spot is the first of the three.
            Vector2 hereAt = Screen(-15f, -20f);
            TryPick(hereAt, out Vector3 hereSpot, out _);
            OpenModelMenu(hereAt, hereSpot);
            _bar.OpenSubOf(MenuModel, BarSubSection);
            bool hereThree = _sectionHere != null && _sectionHere.GetItemIndex(SectionHereThreePoints) == _sectionHere.GetItemIndex(SectionHereFacing) + 1
                && _sectionHere.GetItemText(_sectionHere.GetItemIndex(SectionHereThreePoints)) == "Through three points, starting here";
            _bar.Close();
            MenuChosen(SectionHereThreePoints);
            Check("three points: a right-click on the bone offers it under Slice here, with that spot as the first",
                hereThree && PickingThreePoints && _threePoints!.Count == 1 && _threePoints[0].DistanceTo(InModel(hereSpot)) < 1e-4f && _toolHintText.Text.Contains("click the second spot"));
            _modelPanel.StartPicking(AnnotationKind.Point);
            Check("three points: starting to place a feature stops the picking of spots, so that one thing at a time takes the clicks",
                !PickingThreePoints && _modelPanel.IsPicking && _section != null && _section.Kind == SectionKind.ThreePoints);

            // A click on a point feature's mark takes the feature's exact place: a plane through landmarks.
            SetSection(null);
            OnTap(Screen(-8f, -6f));
            Annotation landmark = _modelPanel.AllAnnotations().Last(a => a.Kind == AnnotationKind.Point);
            await Frames(2);
            Vector3 landmarkAt = new((float)landmark.Start[0], (float)landmark.Start[1], (float)landmark.Start[2]);
            Vector2 besideMark = _rig.Camera.UnprojectPosition(_subject.GlobalTransform * landmarkAt) + new Vector2(5f, 4f);
            MenuChosen(SectionThreePoints);
            OnTap(besideMark);
            bool tookMark = _threePoints!.Count == 1 && _threePoints[0] == landmarkAt;
            OnTap(spotB);
            OnTap(spotC);
            await SectionLaid();
            Check("three points: a click beside a point feature's mark takes the feature's exact place, and the plane passes through it",
                tookMark && _section is { Kind: SectionKind.ThreePoints } && Mathf.Abs((float)_section.Beyond(landmarkAt.X, landmarkAt.Y, landmarkAt.Z)) < 1e-4f);
            // Left as it was found for the checks that follow.
            _modelPanel.Select(landmark.Id);
            _modelPanel.DeleteSelected();
            SetSection(null);
            MenuChosen(SectionThreePoints);
            MenuChosen(DisplayReset);
            Check("three points: putting the display back stops the picking too", !PickingThreePoints && _section == null && !_toolHint.Visible);
            await Frames(2);

            // ---- A section kept as a feature of the scan.
            MenuChosen(SectionAcross);
            await SectionLaid();
            await WaitForSurface();
            SectionPlane planeKept = _section!;
            double liveArea = _outline!.Area;
            int featuresBeforeSection = _modelPanel.AllAnnotations().Count();
            OpenSectionPopup(clickedAt);
            bool keepOffered = _sectionPopup.GetItemIndex(SectionKeep) > 0 && !_sectionPopup.IsItemDisabled(_sectionPopup.GetItemIndex(SectionKeep)) && CanKeepSection;
            _sectionPopup.Hide();
            MenuChosen(SectionKeep);
            await Frames(3);
            Annotation? keptFeature = _modelPanel.AllAnnotations().LastOrDefault(a => a.Kind == AnnotationKind.Section);
            Check($"slice feature: 'Keep as a feature' on the slice's menu makes a feature of the plane on show, named and saved with the scan ({keptFeature?.Name})",
                keepOffered && keptFeature != null && keptFeature.Section == planeKept.ToWord() && keptFeature.Name == "Slice 1" && !keptFeature.Study
                && _modelPanel.AllAnnotations().Count() == featuresBeforeSection + 1 && _modelPanel.SelectedId == keptFeature.Id
                && Saved().Annotations.Any(a => a.Id == keptFeature.Id && a.Kind == AnnotationKind.Section && a.Section == planeKept.ToWord()));
            SectionOutline? featureOutline = keptFeature == null ? null : _annotationLayer.OutlineOf(keptFeature, _surface);
            MeshInstance3D? featureLines = _annotationLayer.FindChild("section", true, false) as MeshInstance3D;
            Check($"slice feature: its outline is cut from the scan's surface, the same line the slice itself shows, and drawn on the scan as lines over it (area {featureOutline?.Area:0} against {liveArea:0})",
                featureOutline is { Closed: true, Pieces: 1 } && Mathf.Abs((float)(featureOutline.Area / liveArea) - 1f) < 1e-4f && Mathf.Abs((float)(featureOutline.Area / (Mathf.Pi * 900.0)) - 1f) < 0.01f
                && featureLines is { Mesh: ArrayMesh, MaterialOverride: BaseMaterial3D { NoDepthTest: true } } && featureLines.Mesh.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length >= 40);
            string keptDetails = keptFeature == null ? "" : KeptSectionDetails(keptFeature);
            Check($"slice feature: the list gives its area beside its name, and its details give the full figures ({_modelPanel.SectionValue?.Invoke(keptFeature!)})",
                keptFeature != null && featureOutline != null && _modelPanel.SectionValue!(keptFeature) == Measure.ShowArea(featureOutline.Area) && keptDetails.StartsWith("Slice: across the length")
                && keptDetails.Contains("Round the outside: ") && keptDetails.Contains("Area of bone: " + Measure.ShowArea(featureOutline.Area)) && AnnotationLayer.HasFigures(keptFeature)
                && AnnotationLayer.KindWord(AnnotationKind.Section) == "slice");
            List<(int Id, string Text, bool Available)> keptMenu = keptFeature == null ? new() : _modelPanel.MenuFor(keptFeature.Id);
            SetSection(null);
            await Frames(3);
            bool outlineStays = _section == null && _annotationLayer.FindChild("section", true, false) is MeshInstance3D { Visible: true };
            await Snapshot("section-06-kept-as-a-feature");
            _modelPanel.MenuAction(keptFeature!.Id, ModelPanel.MenuLaySection);
            await SectionLaid();
            Check("slice feature: with the slice removed its outline stays on the scan, and 'Lay this slice again' on its right-click cuts the scan there once more",
                outlineStays && keptMenu.Any(m => m.Id == ModelPanel.MenuLaySection && m.Text == ModelPanel.MenuLaySectionText && m.Available) && keptMenu.All(m => m.Id != ModelPanel.MenuPlaceAgain)
                && keptMenu.Any(m => m.Id == ModelPanel.MenuDelete) && _section != null && _section.Equals(planeKept) && StateLineNow().SequenceEqual(new[] { "Slice: across the length" }));
            Check("slice feature: a height can be measured above its plane, from its right-click or from \"+ Height…\"",
                keptMenu.Any(m => m.Id == ModelPanel.MenuHeightFrom && m.Text == ModelPanel.MenuHeightFromText && m.Available)
                && _modelPanel.PlanesToMeasureFrom().Any(p => p.Feature.Id == keptFeature.Id && p.Text == "Above Slice 1 (a kept slice)")
                && _modelPanel.HeightMenuLines().Any(l => l.Text == "Above Slice 1 (a kept slice)" && l.Available));
            SetSection(null);
            bool saveOffered = keptMenu.Any(m => m.Id == ModelPanel.MenuSaveOutline && m.Text == ModelPanel.MenuSaveOutlineText && m.Available);
            _modelPanel.MenuAction(keptFeature.Id, ModelPanel.MenuSaveOutline);
            await SectionLaid();
            await Frames(3);
            bool askedWhere = _outlineDialog is { Visible: true } && _outlineDialog.CurrentFile.EndsWith(".svg");
            _outlineDialog?.Hide();
            Check("slice feature: 'Save its outline…' on its right-click lays the slice again and asks where to save its outline",
                saveOffered && _section != null && _section.Equals(planeKept) && askedWhere && !_saveOutlineWhenLaid);
            SetSection(null);
            _modelPanel.MenuAction(keptFeature.Id, ModelPanel.MenuShowHide);
            await Frames(2);
            bool hiddenAway = _annotationLayer.FindChild("section", true, false) == null && !_modelPanel.AllAnnotations().First(a => a.Id == keptFeature.Id).Shown;
            _modelPanel.MenuAction(keptFeature.Id, ModelPanel.MenuShowHide);
            await Frames(2);
            bool shownAgain = _annotationLayer.FindChild("section", true, false) != null;
            _modelPanel.Select(keptFeature.Id);
            _modelPanel.DeleteSelected();
            await Frames(2);
            bool deleted = _modelPanel.AllAnnotations().All(a => a.Kind != AnnotationKind.Section) && _annotationLayer.FindChild("section", true, false) == null;
            bool sectionUndone = _modelPanel.Undo();
            await Frames(2);
            Check($"slice feature: it is hidden and shown, deleted and brought back by Undo like any other feature (hidden {hiddenAway}, shown {shownAgain}, deleted {deleted}, undone {sectionUndone})",
                hiddenAway && shownAgain && deleted && sectionUndone && _modelPanel.AllAnnotations().Any(a => a.Id == keptFeature.Id && a.Section == planeKept.ToWord())
                && _annotationLayer.FindChild("section", true, false) != null);
            // Left as it was found for the checks that follow.
            _modelPanel.Select(keptFeature.Id);
            _modelPanel.DeleteSelected();
            await Frames(2);

            SetSection(null);
            _rig.ResetView(snap: true);
            await Frames(2);

            // ---- The brush by touch: one finger paints, two fingers turn the view.
            void Touch(int finger, Vector2 at, bool down) => _input._UnhandledInput(new InputEventScreenTouch { Index = finger, Position = at, Pressed = down });
            void Drag(int finger, Vector2 from, Vector2 to) => _input._UnhandledInput(new InputEventScreenDrag { Index = finger, Position = to, Relative = to - from });
            _modelPanel.ResumePainting(brushed.Id);
            double beforeTouch = PaintedArea();
            Vector3 sideBeforeTouch = CameraSide(), pivotBeforeTouch = _rig.Pivot;
            Vector2 finger = Screen(-24f, 30f);
            Touch(0, finger, true);
            bool nothingYet = System.Math.Abs(PaintedArea() - beforeTouch) < 0.01;
            for (float degrees = -20f; degrees <= 24f; degrees += 4f)
            {
                Drag(0, finger, Screen(degrees, 30f));
                finger = Screen(degrees, 30f);
            }
            Touch(0, finger, false);
            double touched = PaintedArea();
            Check($"brush by touch: one finger dragged over the model paints and does not turn it ({touched - beforeTouch:0} mm² added)",
                nothingYet && touched > beforeTouch + 50 && CameraSide().DistanceTo(sideBeforeTouch) < 1e-5f && _modelPanel.IsPainting);
            Vector2 first = Screen(-10f, 0f), second = Screen(10f, 0f), across = new(80f, 0f);
            Touch(0, first, true);
            Touch(1, second, true);
            Drag(0, first, first + across);
            Drag(1, second, second + across);
            Touch(0, first + across, false);
            Touch(1, second + across, false);
            await ViewSettled();
            Check("brush by touch: two fingers moving together turn the model and paint nothing",
                System.Math.Abs(PaintedArea() - touched) < 0.01 && CameraSide().DistanceTo(sideBeforeTouch) > 0.05f && _rig.Pivot.DistanceTo(pivotBeforeTouch) < 1e-4f);
            Touch(0, Screen(0f, 62f), true);
            Touch(0, Screen(0f, 62f), false);
            Check("brush by touch: a tap is one dab of the brush", PaintedArea() > touched + 3);
            _modelPanel.StopPainting();
            Touch(0, first, true);
            Touch(1, second, true);
            Drag(0, first, first - across);
            Drag(1, second, second - across);
            Touch(0, first - across, false);
            Touch(1, second - across, false);
            await ViewSettled();
            Check("brush by touch: with the brush put down, two fingers slide the view as before; the model still turns about the same point (D-169)",
                _rig.ViewCentre.DistanceTo(pivotBeforeTouch) > 0.5f && _rig.Pivot.DistanceTo(pivotBeforeTouch) < 1e-3f && !_input.PaintMode);
            _rig.CentreTheScan();
            await ViewSettled();
            _rig.ResetView(snap: true);
            await Frames(3);

            int stepsBack = 0;
            while (File.ReadAllText(ballSettings) != settingsBeforeUndo && _modelPanel.Undo()) stepsBack++;
            Check($"undo: stepping all the way back ({stepsBack} steps) returns the model's saved settings exactly as they were", File.ReadAllText(ballSettings) == settingsBeforeUndo);
            point = Now(point.Id);
            area = Now(area.Id);
            brushed = Now(brushed.Id);
            distance = Now(distance.Id);
            polygon = Now(polygon.Id);

            // ---- Rulers on the edges of the model view.
            _rulersButton.ButtonPressed = true;
            await Frames(3);
            bool scaled = _rulers.WorkOutScale(out _);
            float tenAcross = _rig.Camera.UnprojectPosition(_rig.Pivot).DistanceTo(_rig.Camera.UnprojectPosition(_rig.Pivot + _rig.Camera.GlobalBasis.X * 10f));
            Check($"rulers: the scale is true at the centre of the view (10 mm spans {tenAcross:0.0} pixels; marks every {_rulers.Step:0.##} mm)",
                scaled && _rulers.Visible && System.Math.Abs(tenAcross * _rulers.UnitsPerPixel - 10.0) < 0.1 && _rulers.Step / _rulers.UnitsPerPixel >= 70
                && _rulers.Size.DistanceTo(_viewArea.Size) < 1f && _rulers.Position.DistanceTo(_viewArea.GlobalPosition) < 1f);
            await Snapshot("rulers-1");
            double stepBefore = _rulers.Step;
            _rig.ZoomBy(0.25f);
            await ViewSettled();
            await Frames(2);
            _rulers.WorkOutScale(out _);
            Check($"rulers: zooming in makes the marks finer ({stepBefore:0.##} mm, then {_rulers.Step:0.##} mm)", _rulers.Step < stepBefore);
            await Snapshot("rulers-2-zoomed-in");
            _rulersButton.ButtonPressed = false;

            // ---- Spin speed, the ring of the gyro ball, and resetting the orientation.
            _spinFaster.EmitSignal(BaseButton.SignalName.Pressed);
            Check("spin: + makes the turntable faster, and the tooltip says how fast", System.Math.Abs(_spinTurnSeconds - 20f / 1.5f) < 0.01f && _spinButton.TooltipText.Contains("13.3 seconds"));
            _spinSlower.EmitSignal(BaseButton.SignalName.Pressed);
            _spinSlower.EmitSignal(BaseButton.SignalName.Pressed);
            Check("spin: − makes it slower", System.Math.Abs(_spinTurnSeconds - 30f) < 0.01f);
            SetSpinSeconds(0.1f);
            Check("spin: the speed stops at a fastest and a slowest", _spinTurnSeconds == FastestSpin && _spinFaster.Disabled && !_spinSlower.Disabled);
            SetSpinSeconds(20f);

            _rig.ResetView(snap: true);
            await ViewSettled();
            Basis upright = _rig.ViewBasis;
            _gizmo.Press(_gizmo.OnRing(0f));
            for (int i = 1; i <= 10; i++) _gizmo.Move(_gizmo.OnRing(0.05f * i));
            _gizmo.Release(_gizmo.OnRing(0.5f));
            await ViewSettled();
            Check("gyro ball: dragging round the ring still rolls the view", upright.Z.Dot(_rig.ViewBasis.Z) > 0.999f && upright.X.AngleTo(_rig.ViewBasis.X) is > 0.45f and < 0.55f);
            _rig.ResetView(snap: true);
            await ViewSettled();
            Vector2 near = _gizmo.OnRing(Mathf.Pi), far = _gizmo.OnRing(0f);
            _gizmo.Press(near);
            for (int i = 1; i <= 42; i++) _gizmo.Move(near.Lerp(far, i / 42f));
            _gizmo.Release(far);
            await ViewSettled();
            Check($"gyro ball: pulling the ring right across the ball flips the model over (the view turned {Mathf.RadToDeg(upright.Z.AngleTo(_rig.ViewBasis.Z)):0} degrees)",
                upright.Z.Dot(_rig.ViewBasis.Z) < -0.9f);
            await Snapshot("gyro-1-flipped");
            _rig.ZoomBy(0.5f);
            _rig.OrbitBy(new Vector2(40f, -90f));
            await ViewSettled();
            float zoomed = _rig.Distance;
            _rig.ResetOrientation();
            await ViewSettled();
            Check("reset orientation: the model turns back to its starting view and the zoom is kept",
                new Quaternion(_rig.ViewBasis).AngleTo(new Quaternion(_rig.HomeBasis)) < 0.01f && Mathf.Abs(_rig.Distance - zoomed) < zoomed * 0.01f);
            _rig.ResetView(snap: true);

            // ---- The light: shown on the light ball, and moved by dragging on it or by Alt+drag on the model.
            Vector3 LightInView() => _rig.Camera.GlobalBasis.Inverse() * _keyLight.GlobalBasis.Z;
            Check("light: it starts above, to the right and in front of the model, and the light ball shows it there",
                LightInView().DistanceTo(DefaultLight) < 1e-3f && DefaultLight.X > 0.3f && DefaultLight.Y > 0.3f && DefaultLight.Z > 0.3f
                && _lightBall.Direction.DistanceTo(DefaultLight) < 1e-4f && !_lightBall.IsBehind);
            Check("light ball: its middle is light from the viewer, its rim light from the side, and past the rim the light goes round behind",
                LightBall.DirectionAt(Vector2.Zero).DistanceTo(Vector3.Back) < 1e-5f && LightBall.DirectionAt(new Vector2(1f, 0f)).DistanceTo(Vector3.Right) < 1e-4f
                && LightBall.DirectionAt(new Vector2(0f, -1f)).DistanceTo(Vector3.Up) < 1e-4f
                && LightBall.DirectionAt(new Vector2(1.5f, 0f)).DistanceTo(new Vector3(0.5f, 0f, -0.8660254f)) < 1e-4f
                && LightBall.DirectionAt(new Vector2(-3f, 0f)).DistanceTo(Vector3.Forward) < 1e-4f);
            Vector3 fromLeft = LightBall.DirectionAt(new Vector2(-0.6f, 0.3f));
            _lightBall.DragTo(_lightBall.BallCentre + new Vector2(-0.6f, 0.3f) * _lightBall.BallRadius);
            await Frames(2);
            Check("light ball: dragging on it moves the light there (here to the left and a little below)",
                LightInView().DistanceTo(fromLeft) < 1e-3f && fromLeft.X < -0.5f && fromLeft.Y < -0.2f && fromLeft.Z > 0.5f);
            await Snapshot("light-1-from-the-left");
            _rig.OrbitBy(new Vector2(160f, 40f));
            await ViewSettled();
            Check("light: it keeps its place as the viewer sees it while the model is turned under it", LightInView().DistanceTo(fromLeft) < 1e-3f);
            Vector3 behind = new Vector3(0.3f, 0.4f, -0.866f).Normalized();
            _lightBall.DragTo(_lightBall.PositionFor(behind));
            await Frames(2);
            Check("light ball: dragged past its rim, the light is behind the model and the ball says so",
                _lightBall.IsBehind && LightInView().DistanceTo(behind) < 2e-3f && _lightBall.PositionFor(behind).DistanceTo(_lightBall.BallCentre) > _lightBall.BallRadius);
            await Snapshot("light-2-from-behind");
            _lightBall._GuiInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, DoubleClick = true, Position = _lightBall.BallCentre });
            Check("light ball: a double-click puts the light back where it starts", LightInView().DistanceTo(DefaultLight) < 1e-3f && _lightBall.Direction.DistanceTo(DefaultLight) < 1e-4f);
            Vector3 sideBeforeLight = CameraSide();
            _input._UnhandledInput(new InputEventMouseMotion { ButtonMask = MouseButtonMask.Left, AltPressed = true, Relative = new Vector2(-150f, 0f), Position = Screen(0f, 0f) });
            await Frames(2);
            Check("light: holding Alt and dragging on the model carries the light the way the pointer goes, and does not turn the model",
                LightInView().X < DefaultLight.X - 0.5f && Mathf.Abs(LightInView().Y - DefaultLight.Y) < 1e-3f && CameraSide().DistanceTo(sideBeforeLight) < 1e-5f
                && _lightBall.Direction.DistanceTo(_lightDirection) < 1e-4f);
            SetLight(DefaultLight);
            _rig.ResetView(snap: true);
            await Frames(3);

            // ---- Units: millimetres or inches, for every figure shown. Nothing saved changes.
            string savedBeforeUnits = File.ReadAllText(ballSettings);
            string NameOnModel(string id) => _labels.Entries.First(e => e.Id == id && !e.Minor).Text;
            string distanceInMillimetres = NameOnModel(distance.Id);
            double overall = Measure.Length(distance.Path);
            PressOtherUnit();
            await Frames(2);
            Check($"units: in inches, a distance reads in inches on the model and in its details ({Measure.Inches(overall / 25.4)})",
                Measure.Unit == LengthUnit.Inches && _unitsChoice.On == 1 && NameOnModel(distance.Id).EndsWith(Measure.Inches(overall / 25.4))
                && _modelPanel.DetailsOf(distance).Contains("Overall: " + Measure.Inches(overall / 25.4)) && !_modelPanel.DetailsOf(distance).Contains(" mm"));
            Check("units: areas read in square inches", NameOnModel(polygon.Id).EndsWith(" in\u00b2") && _modelPanel.DetailsOf(polygon).Contains(" in\u00b2") && !_modelPanel.DetailsOf(polygon).Contains(" mm"));
            _rulersButton.ButtonPressed = true;
            await Frames(3);
            bool inchRulers = _rulers.WorkOutScale(out _);
            double leadingDigit = _rulers.ShownStep / System.Math.Pow(10, System.Math.Floor(System.Math.Log10(_rulers.ShownStep) + 1e-9));
            Check($"units: the rulers are marked in inches, numbered every {_rulers.ShownStep:0.###} in",
                inchRulers && _rulers.UnitName == "in" && System.Math.Abs(_rulers.Step - _rulers.ShownStep * 25.4) < 1e-9 && _rulers.Step / _rulers.UnitsPerPixel >= 70
                && new[] { 1.0, 2.0, 5.0 }.Any(m => System.Math.Abs(leadingDigit - m) < 1e-6));
            await Snapshot("units-1-inches");
            _rulersButton.ButtonPressed = false;
            PressOtherUnit();
            await Frames(2);
            Check("units: back in millimetres every figure reads as before, and nothing saved has changed",
                Measure.Unit == LengthUnit.Millimetres && NameOnModel(distance.Id) == distanceInMillimetres && File.ReadAllText(ballSettings) == savedBeforeUnits);

            // ---- A measurement's figures can be left off the model and the list.
            string savedBeforeFigures = File.ReadAllText(ballSettings);
            bool hadFigures = NameOnModel(distance.Id).Contains(": ") && _labels.Entries.Any(e => e.Id == distance.Id && e.Minor);
            _modelPanel.SetFiguresFor(distance.Id, false);
            await Frames(2);
            Check("figures: a distance's figures can be hidden: its name stays on the model, its lengths do not",
                hadFigures && NameOnModel(distance.Id) == distance.Name.Trim() && !_labels.Entries.Any(e => e.Id == distance.Id && e.Minor)
                && !Saved().Annotations.First(a => a.Id == distance.Id).Figures);
            Check("figures: the details still give them, and the menu offers to show them again",
                _modelPanel.DetailsOf(_modelPanel.AllAnnotations().First(a => a.Id == distance.Id)).Contains("Overall: ")
                && _modelPanel.MenuFor(distance.Id).Any(m => m.Id == ModelPanel.MenuFigures && m.Text == ModelPanel.MenuFiguresText));
            _modelPanel.MenuAction(polygon.Id, ModelPanel.MenuFigures);
            await Frames(2);
            Check("figures: a polygon's area and side lengths can be hidden from its menu", !NameOnModel(polygon.Id).Contains("mm") && !_labels.Entries.Any(e => e.Id == polygon.Id && e.Minor));
            await Snapshot("figures-1-hidden");
            Check("figures: a point has no figures to hide", _modelPanel.MenuFor(point.Id).All(m => m.Id != ModelPanel.MenuFigures));
            _modelPanel.Undo();
            _modelPanel.Undo();
            await Frames(2);
            Check("figures: hiding them can be undone, and everything reads as before", NameOnModel(distance.Id) == distanceInMillimetres && File.ReadAllText(ballSettings) == savedBeforeFigures);
            distance = _modelPanel.AllAnnotations().First(a => a.Id == distance.Id);
            polygon = _modelPanel.AllAnnotations().First(a => a.Id == polygon.Id);

            // ---- The grid behind the model, and how the rulers and the grid can be changed.
            _gridButton.ButtonPressed = true;
            await Frames(3);
            (int smallLines, int numberedLines) = _grid.Drawn;
            Check($"grid: with the grid on, lines are drawn at the rulers' marks, the numbered ones heavier ({numberedLines} numbered, {smallLines} small), with or without the rulers",
                _rulerSettings.Grid && !_rulerSettings.Rulers && numberedLines >= 4 && smallLines > numberedLines && _rulers.Parts > 1);
            await Snapshot("grid-1-behind-the-model");
            _rulersButton.ButtonPressed = true;
            _rulerSettings.MajorStep = 20;
            _rulerSettings.Divisions = 2;
            _rulerSettings.GridColour = 1;
            _rulerSettings.RulerColour = 3;
            _rulerSettings.TextSize = 2;
            _rulerSettings.GridStrength = 1f;
            await Frames(3);
            Check("grid: a chosen spacing and number of small steps are used by the rulers and the grid alike",
                System.Math.Abs(_rulers.ShownStep - 20) < 1e-9 && _rulers.Parts == 2 && !_rulers.ChosenStepSetAside && _grid.Drawn.Small > 0 && _grid.Drawn.Numbered > 0);
            OpenRulerOptions();
            await Frames(3);
            Vector2 optionsRoom = GetViewport().GetVisibleRect().Size;
            Check($"grid: \"Rulers and grid options…\" in the Display part opens a window of its own, with a title, wholly inside the app's window (at {_rulerOptions.Position}, {_rulerOptions.Size} in {optionsRoom})",
                _rulerOptionsButton.IsVisibleInTree() && _rulerOptionsButton.Text == "Rulers and grid options…" && _rulerOptions.Visible && _rulerOptions.Title == "Rulers and grid" && !_rulerOptions.Exclusive
                && _rulerOptions.Size.X >= 300 && _rulerOptions.Size.Y >= 300 && _rulerOptions.Position.X >= 0 && _rulerOptions.Position.Y >= 30
                && _rulerOptions.Position.X + _rulerOptions.Size.X <= optionsRoom.X && _rulerOptions.Position.Y + _rulerOptions.Size.Y <= optionsRoom.Y
                && _gridHeavyPick.IsVisibleInTree() && _gridSmallPick.IsVisibleInTree() && _gridColourChoice.IsVisibleInTree());
            Check("grid: the options show the settings as they stand",
                _rulerOptions.Visible && _stepChoice.GetItemText(_stepChoice.Selected) == "20 mm" && _divisionChoice.GetItemText(_divisionChoice.Selected) == "2"
                && _gridColourChoice.GetItemText(_gridColourChoice.Selected) == "Blue" && _textSizeChoice.GetItemText(_textSizeChoice.Selected) == "Large");
            await Snapshot("grid-2-options");
            _rulerOptions.Hide();
            _rulerSettings.MajorStep = 1;
            await Frames(3);
            Check($"grid: a spacing that would crowd the marks together at this zoom is set aside for the automatic one ({_rulers.ShownStep:0.##} mm)",
                _rulers.ChosenStepSetAside && _rulers.ShownStep > 1 && _rulers.Step / _rulers.UnitsPerPixel >= 70);
            PressOtherUnit();
            bool stepForgotten = _rulerSettings.MajorStep == 0 && _stepChoice.GetItemText(_stepChoice.Selected) == "Automatic" && _stepChoice.GetItemText(1).EndsWith(" in");
            PressOtherUnit();
            Check("grid: a spacing chosen in one unit is dropped when the unit changes, and the choices are then in the new unit", stepForgotten && Measure.Unit == LengthUnit.Millimetres);
            // The grid's two colours, each chosen freely.
            static bool SameInk(Color a, Color b) => Mathf.Abs(a.R - b.R) < 0.01f && Mathf.Abs(a.G - b.G) < 0.01f && Mathf.Abs(a.B - b.B) < 0.01f;
            Color blueInk = RulerSettings.Colours[1].Colour, pink = new(1f, 0.2f, 0.6f), leaf = new(0.1f, 0.9f, 0.3f);
            _rulerSettings.GridColour = 1;
            OpenRulerOptions();
            await Frames(3);
            bool namedFirst = _gridColourChoice.GetItemText(_gridColourChoice.ItemCount - 1) == RulerSettings.OwnColoursName && SameInk(_gridHeavyPick.Color, blueInk) && SameInk(_gridSmallPick.Color, blueInk)
                && SameInk(_grid.HeavyDrawnIn, blueInk) && SameInk(_grid.SmallDrawnIn, blueInk) && !_gridHeavyPick.EditAlpha;
            _gridHeavyPick.EmitSignal(ColorPickerButton.SignalName.ColorChanged, pink);
            await Frames(3);
            Check($"grid: a colour chosen for the heavier lines is drawn there, the small lines keep theirs, and the colour choice reads '{RulerSettings.OwnColoursName}' (named first {namedFirst})",
                namedFirst && _rulerSettings.GridColour == RulerSettings.OwnColours && _gridColourChoice.GetItemText(_gridColourChoice.Selected) == RulerSettings.OwnColoursName
                && _grid.Drawn.Numbered > 0 && _grid.Drawn.Small > 0 && SameInk(_grid.HeavyDrawnIn, pink) && SameInk(_grid.SmallDrawnIn, blueInk) && SameInk(_gridSmallPick.Color, blueInk)
                && _grid.HeavyDrawnIn.A > _grid.SmallDrawnIn.A);
            _gridSmallPick.EmitSignal(ColorPickerButton.SignalName.ColorChanged, leaf);
            await Frames(3);
            Check("grid: the small lines take a colour of their own too, and the heavier lines keep theirs", SameInk(_grid.SmallDrawnIn, leaf) && SameInk(_grid.HeavyDrawnIn, pink) && SameInk(_gridHeavyPick.Color, pink));
            await Snapshot("grid-3-own-colours");
            // The window stays open while colours are chosen; it closes by its own button, and opens again from the View menu, also while the row of buttons is collapsed.
            bool stayedOpen = _rulerOptions.Visible;
            _rulerOptions.EmitSignal(Window.SignalName.CloseRequested);
            await Frames(2);
            bool closedByItsButton = !_rulerOptions.Visible;
            _displayPart.Open = false;
            await Frames(2);
            bool lineInMenu = _displayPart.IsAncestorOf(_rulerOptionsButton);
            MenuChosen(ViewRulerOptions);
            await Frames(3);
            Vector2 roomNow = GetViewport().GetVisibleRect().Size;
            bool openedFromMenu = _rulerOptions.Visible && !_rulerOptionsButton.IsVisibleInTree() && _rulerOptions.Position.X >= 0 && _rulerOptions.Position.Y >= 30
                && _rulerOptions.Position.X + _rulerOptions.Size.X <= roomNow.X && _rulerOptions.Position.Y + _rulerOptions.Size.Y <= roomNow.Y && _gridHeavyPick.IsVisibleInTree();
            await Snapshot("grid-4-options-window");
            _displayPart.Open = true;
            Check($"grid: the options window stays open while colours are chosen, closes by its own button, and opens from View > Rulers and grid options… even with the Display part folded (stayed {stayedOpen}, closed {closedByItsButton}, in the menu {lineInMenu}, opened {openedFromMenu})",
                stayedOpen && closedByItsButton && lineInMenu && openedFromMenu);
            _rulerOptions.Hide();
            await Frames(2);
            ConfigFile gridKept = LayoutNow();
            _gridColourChoice.Select(2);
            _gridColourChoice.EmitSignal(OptionButton.SignalName.ItemSelected, 2);
            await Frames(3);
            bool namedAgain = _rulerSettings.GridColour == 2 && SameInk(_grid.HeavyDrawnIn, RulerSettings.Colours[2].Colour) && SameInk(_grid.SmallDrawnIn, RulerSettings.Colours[2].Colour)
                && SameInk(_gridHeavyPick.Color, RulerSettings.Colours[2].Colour);
            _gridColourChoice.Select(RulerSettings.OwnColours);
            _gridColourChoice.EmitSignal(OptionButton.SignalName.ItemSelected, RulerSettings.OwnColours);
            await Frames(3);
            Check("grid: a named colour takes both lines again, and 'Your own colours' brings the two chosen back", namedAgain && SameInk(_grid.HeavyDrawnIn, pink) && SameInk(_grid.SmallDrawnIn, leaf));
            _rulerSettings.Reset();
            FillRulerOptions();
            await Frames(3);
            bool gridAsNew = _rulerSettings.GridColour == 0 && SameInk(_gridHeavyPick.Color, RulerSettings.Colours[0].Colour) && SameInk(_grid.SmallDrawnIn, RulerSettings.Colours[0].Colour);
            ReadLayout(gridKept);
            await Frames(3);
            Check($"grid: the defaults put the first colour back, and your own colours are kept with the window's layout (as new {gridAsNew}; kept as {gridKept.GetValue("view", "grid_own_heavy", "")} and {gridKept.GetValue("view", "grid_own_small", "")})",
                gridAsNew && _rulerSettings.GridColour == RulerSettings.OwnColours && SameInk(_grid.HeavyDrawnIn, pink) && SameInk(_grid.SmallDrawnIn, leaf)
                && _gridColourChoice.GetItemText(_gridColourChoice.Selected) == RulerSettings.OwnColoursName);
            _rulerSettings.Reset();
            _rulersButton.ButtonPressed = false;
            _gridButton.ButtonPressed = false;
            await Frames(3);
            Check("grid: switched off, nothing is drawn behind the model", _grid.Drawn == (0, 0) && !_rulers.Visible);

            // ---- The light can be made brighter and dimmer.
            _lightBrighter.EmitSignal(Button.SignalName.Pressed);
            _lightBrighter.EmitSignal(Button.SignalName.Pressed);
            Check("light: + makes the main light brighter, a tenth at a time, and the light ball and its figure follow",
                Mathf.Abs(_keyLight.LightEnergy - 0.85f * 1.2f) < 1e-4f && Mathf.Abs(_lightBall.Level - 1.2f) < 1e-4f && _lightCaption.Text == "120%");
            for (int i = 0; i < 20; i++) _lightDimmer.EmitSignal(Button.SignalName.Pressed);
            Check("light: − dims it, down to off and no further", _keyLight.LightEnergy == 0f && _lightCaption.Text == "0%" && _lightDimmer.Disabled);
            SetLightLevel(99f);
            Check("light: it stops at three times as bright", Mathf.Abs(_keyLight.LightEnergy - 0.85f * 3f) < 1e-4f && _lightBrighter.Disabled);
            await Frames(2);
            await Snapshot("light-3-brightest");
            _lightBall._GuiInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, DoubleClick = true, Position = _lightBall.BallCentre });
            Check("light: a double-click on the light ball puts the brightness back too", Mathf.Abs(_keyLight.LightEnergy - 0.85f) < 1e-4f && _lightCaption.Text == "100%");

            // ---- What is shown of the window, and putting it all back.
            FillMenus();
            Check("menus: the bar's four menus, the model's menu and its sub-menus are filled",
                _bar.IsVisibleInTree() && Enumerable.Range(0, _bar.MenuCount).Where(m => m != _featureMenu && m != _columnsMenu).All(i => _bar.LinesOf(i).Count > 3));
            List<string> switches = FindChildren("*", "Button", true, false).OfType<Button>()
                .Where(b => b.IsVisibleInTree() && b != _leftDock.FoldButton && b != _rightDock.FoldButton && (b.Text is "«" or "»" || new[] { "help", "view buttons", "turn buttons", "bookmarks", "details", "explanations" }
                    .Any(part => b.Text.Equals("Hide " + part, System.StringComparison.OrdinalIgnoreCase) || b.Text.Equals("Show " + part, System.StringComparison.OrdinalIgnoreCase))))
                .Select(b => b.Text).ToList();
            Check("menus: the only buttons left on the display for hiding a part of the window are the fold arrows of the two side sections" + (switches.Count > 0 ? ": " + string.Join(", ", switches) : ""), switches.Count == 0);
            MenuChosen(ViewFirst + ViewPartNamed("Help"));
            MenuChosen(ViewFirst + ViewPartNamed("View and measurements"));
            MenuChosen(ViewFirst + ViewPartNamed("Rulers"));
            MenuChosen(ViewFirst + ViewPartNamed("Details under the scan's name"));
            MenuChosen(ViewFirst + ViewPartNamed("Explanations"));
            _leftDock.Width = 520f;
            SetLightLevel(1.5f);
            await Frames(3);
            _bar.FillAll();
            bool DisplayTicked(int id) => _bar.LinesOf(MenuDisplay).Single(l => l.Id == id).On;
            Check("menus: a part of the window hidden is hidden or collapsed to its heading, one shown is shown, and the bar's Display and the right edge's switches say which",
                _helpFold.Folded && !_helpFold.Content.IsVisibleInTree() && _helpFold.Heading.IsVisibleInTree() && !_spinButton.IsVisibleInTree() && _rightDock.Collapsed && _rulerSettings.Rulers && _rulersButton.ButtonPressed && !_statusLabel.Visible
                && !_modelPanel.ExplanationsShown && !DisplayTicked(BarHints) && !DisplayTicked(BarExplanations) && !DisplayTicked(BarDetailsShown) && !DisplayTicked(BarRight) && DisplayTicked(BarSkeleton));
            await Snapshot("menus-1-parts-hidden");
            _rig.OrbitBy(new Vector2(60f, 20f));
            MenuChosen(ViewDefaults);
            await Frames(3);
            Check("menus: 'Reset the view to how it started' shows every part that is shown at the start, hides the rest, and puts the sizes, the light and the camera back",
                !_helpFold.Folded && _helpFold.Content.IsVisibleInTree() && !_turningPart.Open && _displayPart.Open && _rulersButton.IsVisibleInTree() && !_rightDock.Collapsed && !_leftDock.Collapsed && !_rulerSettings.Rulers && !_rulersButton.ButtonPressed && _statusLabel.Visible
                && _modelPanel.ExplanationsShown && SkeletonShown && !BookmarksShown && Mathf.Abs(_leftDock.Width - DefaultLeftWidth) < 1f && Mathf.Abs(_rightDock.Width - DefaultRightWidth) < 1f
                && _lightCaption.Text == "100%" && _viewParts.All(p => p.Shown() == p.StartsShown));
            SetViewPart(ViewPartNamed("Skeleton"), false);
            await Frames(2);
            bool listHidden = _leftDock.Collapsed && !_tree.IsVisibleInTree() && _bar.IsVisibleInTree() && _leftRail.IsVisibleInTree();
            MenuChosen(ViewFirst + ViewPartNamed("Skeleton"));
            await Frames(2);
            Check("menus: with the Skeleton folded to its rail, its line in the View menu (which a right-click on the model view opens) brings it back", listHidden && !_leftDock.Collapsed && _tree.IsVisibleInTree());

            // ---- Each side section still folds away to its own edge, by the arrow in its heading, with a real click.
            void ClickOn(Control control)
            {
                Vector2 at = control.GlobalPosition + control.Size * 0.5f;
                GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, inLocalCoords: true);
                GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = at, GlobalPosition = at, ButtonMask = MouseButtonMask.Left }, inLocalCoords: true);
                GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = at, GlobalPosition = at }, inLocalCoords: true);
            }
            bool arrowsShown = _leftDock.FoldButton.IsVisibleInTree() && _rightDock.FoldButton.IsVisibleInTree();
            ClickOn(_leftDock.FoldButton);
            await Frames(2);
            ClickOn(_rightDock.FoldButton);
            await Frames(2);
            bool bothFolded = _leftDock.Collapsed && _rightDock.Collapsed && !_leftDock.EdgeStrip.IsVisibleInTree() && _leftRail.IsVisibleInTree() && _rightDock.EdgeStrip.IsVisibleInTree()
                && _leftDock.Size.X < 60f && _rightDock.Size.X < 60f && !_viewParts[ViewPartNamed("Skeleton")].Shown() && !_viewParts[ViewPartNamed("View and measurements")].Shown();
            ClickOn(_leftRail.ButtonAt(LeftSkeleton));
            await Frames(2);
            ClickOn(_rightDock.EdgeStrip);
            await Frames(2);
            Check("slices: the arrow in each side slice's heading folds it away to its edge (the left one to its rail), and the strip, or the rail's word, brings it back",
                arrowsShown && bothFolded && !_leftDock.Collapsed && !_rightDock.Collapsed && _tree.IsVisibleInTree() && _modelPanel.IsVisibleInTree());

            // ---- The bar's Display stays open while its ticked lines are clicked; a line that is not a tick closes it.
            _bar.Open(MenuDisplay);
            await Frames(2);
            bool staysOpen = _bar.LinesOf(MenuDisplay).Single(l => l.Id == BarHints).KeepsOpen && !_bar.LinesOf(MenuDisplay).Single(l => l.Id == BarWindowBack).KeepsOpen;
            bool popupOpen = _bar.OpenMenu == MenuDisplay && DisplayTicked(BarHints) && DisplayTicked(BarExplanations);
            _bar.Press(MenuDisplay, BarHints);
            await Frames(3);
            bool helpOff = _bar.OpenMenu == MenuDisplay && _helpFold.Folded && !DisplayTicked(BarHints) && !_bar.LineButton(MenuDisplay, BarHints)!.GetMeta("bones_line").AsString().StartsWith("✓");
            _bar.Press(MenuDisplay, BarExplanations);
            await Frames(3);
            bool explanationsOff = _bar.OpenMenu == MenuDisplay && !_modelPanel.ExplanationsShown && !DisplayTicked(BarExplanations);
            _bar.Press(MenuDisplay, BarHints);
            _bar.Press(MenuDisplay, BarExplanations);
            await Frames(3);
            bool bothBack = _bar.OpenMenu == MenuDisplay && !_helpFold.Folded && _modelPanel.ExplanationsShown && DisplayTicked(BarHints) && DisplayTicked(BarExplanations);
            Check($"menus: the bar's Display stays open on its ticked lines and closes on the others, and its ticks follow each change (set {staysOpen}, open {popupOpen}, hints off {helpOff}, explanations off {explanationsOff}, both back {bothBack})",
                staysOpen && popupOpen && helpOff && explanationsOff && bothBack);
            _bar.Close();

            // ---- The wheel zooms only while the pointer is over the model view.
            void WheelAt(Vector2 at)
            {
                GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, inLocalCoords: true);
                foreach (bool wheelPressed in new[] { true, false })
                    GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.WheelUp, Pressed = wheelPressed, Position = at, GlobalPosition = at, Factor = 1f }, inLocalCoords: true);
            }
            float wheelStart = _rig.Distance;
            WheelAt(_tree.GlobalPosition + _tree.Size * 0.5f);
            await Frames(2);
            float wheelOverList = _rig.Distance;
            WheelAt(_modelPanel.GlobalPosition + new Vector2(_modelPanel.Size.X * 0.5f, 6f));
            await Frames(2);
            float wheelOverFeatures = _rig.Distance;
            WheelAt(_viewArea.GlobalPosition + _viewArea.Size * new Vector2(0.4f, 0.5f));
            await Frames(2);
            Check($"wheel: over the bone list or the features slice the wheel leaves the model alone; over the model view it zooms ({wheelStart:0.0} -> {_rig.Distance:0.0})",
                Mathf.Abs(wheelOverList - wheelStart) < 1e-4f && Mathf.Abs(wheelOverFeatures - wheelStart) < 1e-4f && _rig.Distance < wheelStart - 1e-3f);
            _rig.ResetView();

            // ---- Each area of the window, the features apart, collapses to its heading and expands again.
            (Bones.Ui.Foldable Area, Control Inside)[] areas =
            {
                (_lightFold, _lightBall), (_helpFold, _helpFold.Content),
            };
            await Frames(2);
            bool Ticked(string part) => _viewParts[ViewPartNamed(part)].Shown();
            bool allExpanded = areas.All(a => !a.Area.Folded && a.Area.Heading.IsVisibleInTree() && a.Area.Heading.Icon != null && a.Inside.IsVisibleInTree() && Ticked(a.Area.What)
                && a.Area.Heading.TooltipText.StartsWith("Collapse"));
            Check($"areas: the light and the help each have a heading with an arrow (the turn buttons, the rulers and units and the view buttons are in the right edge) ({string.Join(", ", areas.Select(a => a.Area.What))})",
                allExpanded && new[] { _lightFold }.All(a => a.Heading.Text == a.What)
                && new[] { _helpFold }.All(a => a.Heading.Text == "" && a.Heading.GlobalPosition.X < a.Content.GlobalPosition.X));
            float middleNeeds = _viewArea.GetParent<Control>().GetCombinedMinimumSize().Y;
            Check($"areas: the headings over and under the model view stand beside their areas, so the middle of the window needs no more height than before ({middleNeeds:0} px; a 1080-line screen leaves about 970)",
                middleNeeds <= 900f);
            float withBar = middleNeeds + _bar.Size.Y + 26f;
            Check($"areas: with the bar across the top and the margins, the window's middle fits the 970 lines a 1080-line screen leaves ({withBar:0} px)", withBar <= 970f);
            await Snapshot("areas-1-all-expanded");
            float helpTall = _helpFold.Size.Y;
            List<string> notCollapsed = new();
            foreach ((Bones.Ui.Foldable fold, Control inside) in areas)
            {
                fold.Heading.EmitSignal(Button.SignalName.Pressed);
                await Frames(3);
                if (!(fold.Folded && fold.Heading.IsVisibleInTree() && fold.Heading.Text == fold.What && !inside.IsVisibleInTree() && !Ticked(fold.What) && fold.Heading.TooltipText.StartsWith("Expand")))
                    notCollapsed.Add(fold.What);
            }
            Check($"areas: pressing a heading collapses its area to the heading alone, and unticks its line in the View menu (failed: {string.Join(", ", notCollapsed)})", notCollapsed.Count == 0);
            Check($"areas: collapsed, an area takes only its heading's room (help {_helpFold.Size.Y:0} of {helpTall:0} px)",
                _helpFold.Size.Y < 40f && _helpFold.Size.Y < helpTall - 40f);
            Check("areas: with every area collapsed, the gyro ball, the model's name, the menus and the features slice are still there",
                _gizmo.IsVisibleInTree() && _titleLabel.IsVisibleInTree() && _bar.IsVisibleInTree() && _modelPanel.IsVisibleInTree() && !_rightDock.Collapsed && !_leftDock.Collapsed);
            Check("areas: the features slice has no such heading: nothing of it is inside a collapsing area",
                !areas.Any(a => a.Area.IsAncestorOf(_modelPanel)) && _rightDock.FindChildren("Heading", "Button", true, false).Count == 0);
            await Snapshot("areas-2-all-collapsed");
            ConfigFile areasKept = LayoutNow();

            // A real press on a heading, through the window; and the View menu's line does the same as the heading.
            Vector2 onHelp = _helpFold.Heading.GlobalPosition + _helpFold.Heading.Size * 0.5f;
            GetViewport().PushInput(new InputEventMouseMotion { Position = onHelp, GlobalPosition = onHelp }, inLocalCoords: true);
            GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = onHelp, GlobalPosition = onHelp, ButtonMask = MouseButtonMask.Left }, inLocalCoords: true);
            GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = onHelp, GlobalPosition = onHelp }, inLocalCoords: true);
            await Frames(3);
            bool pressedOpen = !_helpFold.Folded && _helpFold.Content.IsVisibleInTree() && Ticked("Help");
            MenuChosen(ViewFirst + ViewPartNamed("Light"));
            await Frames(2);
            Check($"areas: a press on a heading in the window expands its area ({pressedOpen}), and the View menu's line does the same as the heading",
                pressedOpen && !_lightFold.Folded && _lightBall.IsVisibleInTree());

            // The details under the scan's name: an arrow before the name.
            bool arrowThere = _detailsArrow.IsVisibleInTree() && _statusLabel.Visible && _statusLabel.Text.Length > 0 && _detailsArrow.TooltipText.StartsWith("Collapse");
            _detailsArrow.EmitSignal(Button.SignalName.Pressed);
            await Frames(2);
            bool detailsGone = !_statusLabel.Visible && _detailsArrow.IsVisibleInTree() && _titleLabel.IsVisibleInTree() && !Ticked("Details under the scan's name") && _detailsArrow.TooltipText.StartsWith("Expand");
            _detailsArrow.EmitSignal(Button.SignalName.Pressed);
            await Frames(2);
            Check($"areas: the arrow before the scan's name collapses the details under it and expands them; the name stays (there {arrowThere}, collapsed {detailsGone})",
                arrowThere && detailsGone && _statusLabel.Visible && Ticked("Details under the scan's name"));

            // What is collapsed is kept with the window's layout.
            foreach ((Bones.Ui.Foldable fold, _) in areas) SetViewPart(ViewPartNamed(fold.What), true);
            await Frames(2);
            bool allBack = areas.All(a => !a.Area.Folded && a.Inside.IsVisibleInTree());
            ReadLayout(areasKept);
            await Frames(2);
            bool keptCollapsed = areas.All(a => a.Area.Folded && !a.Inside.IsVisibleInTree());
            foreach ((Bones.Ui.Foldable fold, _) in areas) SetViewPart(ViewPartNamed(fold.What), true);
            await Frames(3);
            Check($"areas: each area comes back from the View menu, and which areas are collapsed is kept with the window's layout (back {allBack}, kept {keptCollapsed})",
                allBack && keptCollapsed && areas.All(a => !a.Area.Folded));

            // ---- Sections: folded to the edges, made wider, and the name of the model always on show.
            string title = _titleLabel.Text;
            _leftDock.Collapsed = true;
            _rightDock.Collapsed = true;
            _helpFold.Folded = true;
            SetDetailsShown(false);
            await Frames(3);
            Check("layout: with every slice folded away, the model's name is still displayed",
                title.Length > 0 && _titleLabel.IsVisibleInTree() && _titleLabel.Text == title && !_statusLabel.Visible
                && !_tree.IsVisibleInTree() && !_modelPanel.IsVisibleInTree() && _leftDock.Size.X < 60f && _rightDock.Size.X < 60f);
            Check("layout: with the right edge folded away, the gyro ball and the light ball stay on show; the turn buttons, rulers and units go with the right edge",
                _gizmo.IsVisibleInTree() && _lightBall.IsVisibleInTree() && !_spinButton.IsVisibleInTree() && !_rulersButton.IsVisibleInTree() && !_unitsChoice.IsVisibleInTree());
            await Snapshot("layout-1-everything-folded");
            _leftDock.Collapsed = false;
            _rightDock.Collapsed = false;
            _helpFold.Folded = false;
            SetDetailsShown(true);
            _leftDock.Width = 540f;
            _rightDock.Width = 100f;
            await Frames(3);
            Check($"layout: a slice can be made wider, and stops at a narrowest width (bones {_leftDock.Size.X:0} px, features {_rightDock.Size.X:0} px)",
                _leftDock.Size.X is > 540f and < 560f && _rightDock.Width == Bones.Ui.SidePanel.NarrowestWidth && _statusLabel.Visible && _tree.IsVisibleInTree());
            await Snapshot("layout-2-wide-and-narrow");
            _modelPanel.ExplanationsShown = false;
            Check("layout: the explanatory text in the features section can be hidden", !_modelPanel.ExplanationsShown);
            _modelPanel.ExplanationsShown = true;
            _leftDock.Width = 380f;
            _rightDock.Width = 400f;
            await Frames(2);

            // Clear away what the tests above added, so the checks below see what they expect.
            foreach (Annotation extra in _modelPanel.AllAnnotations().Where(a => a.Kind is AnnotationKind.Brush or AnnotationKind.Distance or AnnotationKind.Polygon or AnnotationKind.Angle or AnnotationKind.Fit or AnnotationKind.Height).ToList())
            {
                _modelPanel.Select(extra.Id);
                _modelPanel.DeleteSelected();
            }

            // ---- Coming back to the model: everything is still there.
            SelectInList(box.SpecimenId);
            await Frames(2);
            SelectInList(ball.SpecimenId);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            await WaitForSurface();
            Check("settings: on returning to a model, its orientation, names and annotations are loaded again",
                OrientationOnShow() != null && _viewButtons[0].Text == "Anterior" && _modelPanel.AllAnnotations().Count() == 2 && CameraSide().Dot(Vector3.Back) > 0.999f);

            // ---- A student: sees the pack's annotations, cannot change them, and keeps their own notes apart.
            string productBefore = File.ReadAllText(ballSettings);
            _authoringOverride = false;
            SelectInList(ball.SpecimenId);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            await Frames(3);
            Check("student: the pack's annotations and named views are there", _modelPanel.AllAnnotations().Count() == 2 && !_viewButtons[0].Disabled);
            _modelPanel.Select(point.Id);
            _modelPanel.Rename("Changed by a student");
            _modelPanel.DeleteSelected();
            Check("student: the pack's annotations cannot be renamed or deleted", File.ReadAllText(ballSettings) == productBefore && _modelPanel.AllAnnotations().Count() == 2);
            // ---- Views for everyone: a student names the views of a scan of the collection and says which way it sits, for themselves.
            string studentNotes = Path.Combine(NotesFolder(), ball.SpecimenId + ".json");
            string packsName = _viewButtons[2].Text;
            Check("views: a student has a Views page, without the parts that change the scan itself",
                _modelPanel.PageTitle(1) == "Views" && !_modelPanel.BuilderPartsShown && !_modelPanel.Model!.OwnViews);
            bool studentSet = _modelPanel.SetFromView(BodyDirection.Posterior, BodyDirection.Superior);
            _modelPanel.ChooseTerms("tooth");
            await Frames(2);
            ModelSettings studentKept = ModelSettingsStore.Load(studentNotes, out _);
            Check("views: what a student sets is kept in their own file, and the scan's own settings are untouched",
                studentSet && File.ReadAllText(ballSettings) == productBefore && _modelPanel.Model!.OwnViews && studentKept.Orientation != null && studentKept.TermSet == "tooth");
            Check($"views: the view buttons carry the student's names (was '{packsName}', now '{_viewButtons[2].Text}')",
                _viewButtons[2].Text == "Occlusal" && packsName != "Occlusal" && !_viewButtons[2].Disabled);
            SelectInList(box.SpecimenId);
            await ScanShown();
            SelectInList(ball.SpecimenId);
            await ScanShown();
            await Frames(2);
            Check("views: they are there again when the scan is next shown", _modelPanel.Model!.OwnViews && _viewButtons[2].Text == "Occlusal");
            _modelPanel.ShowTab(1);
            await Frames(3);
            await Snapshot("views-1-a-students-own");
            _modelPanel.ShowTab(0);
            await Frames(2);
            bool backToPack = _modelPanel.UseTheCollectionsViews();
            await Frames(2);
            Check("views: \"Use the collection's views again\" puts the scan's own names back", backToPack && !_modelPanel.Model!.OwnViews && _viewButtons[2].Text == packsName
                && ModelSettingsStore.Load(studentNotes, out _).Orientation == null && File.ReadAllText(ballSettings) == productBefore);
            bool viewsUndone = _modelPanel.Undo();
            await Frames(2);
            bool viewsWereBack = _modelPanel.Model!.OwnViews && _viewButtons[2].Text == "Occlusal";
            _modelPanel.UseTheCollectionsViews();
            await Frames(2);
            Check("views: undo brings the student's own back", viewsUndone && viewsWereBack && !_modelPanel.Model!.OwnViews);
            _rig.ResetView(snap: true);
            await Frames(3);
            _modelPanel.StartPicking(AnnotationKind.Point);
            OnTap(Screen(0f, -25f));
            _modelPanel.Rename("My own note");
            string ownFile = Path.Combine(project, "notes", ball.SpecimenId + ".json");
            Check("student: their own annotation is kept on their computer, not in the pack",
                File.Exists(ownFile) && ModelSettingsStore.Load(ownFile, out _).Annotations is [{ Name: "My own note" }]
                && File.ReadAllText(ballSettings) == productBefore && _modelPanel.AllAnnotations().Count() == 3);
            await Snapshot("model-5-student");
            SelectInList(box.SpecimenId);
            SelectInList(ball.SpecimenId);
            await Frames(2);
            Check("student: their note is there when they come back", _modelPanel.AllAnnotations().Any(a => a.Name == "My own note"));

            // ---- Side of the body.
            _authoringOverride = true;
            SelectInList(box.SpecimenId);
            await Frames(2);
            Check("side: a sided bone starts with medial and lateral on the right sides, and limb terms",
                _modelPanel.Model is { Bone.Side: Side.Left, Product.Labels: { Left: "Lateral", Right: "Medial", Superior: "Proximal" } } && _statusLabel.Text.Contains("Side of the body: left"));
            _modelPanel.SetSideBasis(SideBasis.ReadFromScan);
            Check("side: how the side was settled is saved and shown", File.ReadAllText(boxSettings).Contains(SideBasis.ReadFromScan) && _statusLabel.Text.Contains(SideBasis.ReadFromScan));
            OnSideChange(Side.Right);
            await Frames(2);
            Specimen? refiled = _pack?.Specimens.FirstOrDefault(s => s.Id == box.SpecimenId);
            Check("side: changing the side files the scan under the same bone on the other side, and swaps medial and lateral",
                refiled?.Bone == "femur_r" && _modelPanel.Model is { Bone.Side: Side.Right, Product.Labels: { Right: "Lateral", Left: "Medial" } }
                && _statusLabel.Text.Contains("Side of the body: right")
                && (_tree.GetSelected()?.GetMetadata(0).AsString() == "femur_r" || _tree.GetSelected()?.GetMetadata(0).AsString() == SpecimenPrefix + box.SpecimenId && _tree.GetSelected()?.GetParent()?.GetMetadata(0).AsString() == "femur_r"));
            Check("side: a midline bone has no side to change", realPack.BoneById("sternum")!.Side == Side.Midline && DescribeSideFor(ball.SpecimenId) == "");

            // ---- Bookmarks: a scan and a view of it, kept to come back to.
            string bookmarksFile = Path.Combine(project, "bookmarks.json");
            _bookmarksFileOverride = bookmarksFile;
            LoadBookmarks();
            ShowTestShape();
            await Frames(2);
            Check("bookmarks: there is nothing to bookmark until a scan is on show", AddBookmark() == null && !_bookmarksPanel.CanAdd);
            SelectInList(ball.SpecimenId);
            await Frames(3);
            _rig.OrbitBy(new Vector2(140f, -60f));
            _rig.ZoomBy(0.6f);
            await ViewSettled();
            Quaternion keptTurn = _rig.Orientation;
            float keptDistance = _rig.Distance;
            Bookmark? kept = AddBookmark();
            Check("bookmarks: the view on show is kept under the bone's name, in the list and in a file on this computer",
                kept != null && kept.Name == "Sternum" && kept.Scan == ball.SpecimenId && _bookmarksPanel.RowCount == 1 && _bookmarksPanel.CanAdd
                && File.ReadAllText(bookmarksFile).Contains(ball.SpecimenId));
            // An aid drawn with a scan leaves with it: the scan is put away as it came.
            Node3D leaving = _subject!;
            int LeftBehind(Node under) => (under.HasMeta(DrawnAidMark) ? 1 : 0) + under.GetChildren().Sum(LeftBehind);
            MenuChosen(DisplayTriangles);
            MenuChosen(DisplayInside);
            bool aidsWereOn = LeftBehind(leaving) == 2 * _meshes.Count;
            SetZoomBox(true);
            SelectInList(box.SpecimenId);
            await Frames(3);
            Check("display: a box asked for is forgotten when another scan is shown", !_zoomBoxWanted && !_input.BoxMode);
            Check("display: triangles and the inside tint leave with a scan and are drawn with the next one",
                aidsWereOn && _subject != leaving && (!IsInstanceValid(leaving) || LeftBehind(leaving) == 0) && AidsDrawn(TrianglesName) == _meshes.Count && AidsDrawn(InsideName) == _meshes.Count);
            MenuChosen(DisplayReset);
            Bookmark? other = AddBookmark();
            await Snapshot("bookmarks-1-list");
            bool went = GoToBookmark(kept!.Id);
            await ViewSettled();
            Check("bookmarks: choosing one shows its scan again, turned and zoomed as it was",
                went && _specimenOnShow?.Id == ball.SpecimenId && _rig.Orientation.AngleTo(keptTurn) < 0.01f && Mathf.Abs(_rig.Distance - keptDistance) < keptDistance * 0.01f
                && _bookmarksPanel.SelectedId == kept.Id);
            _rig.OrbitBy(new Vector2(-200f, 90f));
            await ViewSettled();
            GoToBookmark(kept.Id);
            await ViewSettled();
            Check("bookmarks: on the same scan, the view glides back to the bookmark", _rig.Orientation.AngleTo(keptTurn) < 0.01f);
            Check("bookmarks: one can be renamed and moved in the list, and the file follows",
                _bookmarksPanel.RenameSelected("Manubrium, from the left") && File.ReadAllText(bookmarksFile).Contains("Manubrium, from the left")
                && _bookmarks.Bookmarks[0].Id == kept.Id);
            _bookmarksPanel.Move(up: false);
            Check("bookmarks: moved down, it is second in the list and in the file", _bookmarks.Bookmarks[1].Id == kept.Id && BookmarkList.Load(bookmarksFile, out _).Bookmarks[1].Id == kept.Id);
            _bookmarksPanel.DeleteSelected();
            Check("bookmarks: deleting one leaves the scan alone", _bookmarks.Bookmarks.Count == 1 && _bookmarks.Bookmarks[0].Id == other!.Id && _pack!.Specimens.Any(s => s.Id == ball.SpecimenId));
            // ---- A bookmark keeps how the surface was drawn; one made before that was kept leaves the surface alone.
            SelectInList(ball.SpecimenId);
            await Frames(3);
            MenuChosen(DisplaySeeThrough);
            Bookmark? shellMark = AddBookmark();
            Check("bookmarks: one keeps how the surface is drawn, in the list and in the file",
                shellMark != null && shellMark.Surface == BookmarkSurface.SeeThrough && File.ReadAllText(bookmarksFile).Contains("\"see-through\""));
            MenuChosen(DisplayAsScanned);
            GoToBookmark(shellMark!.Id);
            await ViewSettled();
            Check("bookmarks: going to it draws the surface as it was when the view was kept", _surfaceMode == SurfaceMode.SeeThrough && StateLineNow().Contains("See-through"));
            Bookmark fromBefore = _bookmarks.Add("From before", ball.SpecimenId, new double[] { 0, 0, 0, 1 }, keptDistance, new double[] { 0, 0, 0 });
            _bookmarksPanel.Show(_bookmarks);
            GoToBookmark(fromBefore.Id);
            await ViewSettled();
            Check("bookmarks: one made before the surface was kept leaves the surface as it is", fromBefore.Surface == "" && _surfaceMode == SurfaceMode.SeeThrough);
            MenuChosen(DisplayPlain);
            _bookmarksPanel.Select(shellMark.Id);
            Check("bookmarks: updated to the view on show, it keeps the surface on show", _bookmarksPanel.ReplaceSelected() && _bookmarks.Find(shellMark.Id)!.Surface == BookmarkSurface.PlainBone);
            MenuChosen(DisplayAsScanned);
            SelectInList(box.SpecimenId);
            await Frames(3);
            bool otherScanFirst = _specimenOnShow?.Id == box.SpecimenId && _surfaceMode == SurfaceMode.AsScanned;
            GoToBookmark(shellMark.Id);
            await Frames(3);
            await ViewSettled();
            Check("bookmarks: from another scan, its scan is shown and drawn as the bookmark keeps it",
                otherScanFirst && _specimenOnShow?.Id == ball.SpecimenId && _surfaceMode == SurfaceMode.PlainBone && _meshes.Count > 0 && _meshes.All(m => m.MaterialOverride is StandardMaterial3D));
            MenuChosen(DisplayAsScanned);

            // A section is kept with the view, and laid again.
            MenuChosen(SectionAcross);
            await SectionLaid();
            MenuChosen(SectionMove35);
            await SectionLaid();
            SectionPlane keptPlane = _section!;
            Bookmark cutMark = AddBookmark()!;
            Check("bookmarks: one made with a slice on keeps the slice", cutMark.Section.Length > 0 && cutMark.Section == keptPlane.ToWord());
            SetSection(null);
            Bookmark wholeMark = AddBookmark()!;
            Check("bookmarks: one made with no slice keeps none", wholeMark.Section == "" && wholeMark.Surface.Length > 0);
            GoToBookmark(cutMark.Id);
            await ViewSettled();
            await SectionLaid();
            Check("bookmarks: going to one lays its slice again, exactly where it was", _section != null && _section.Equals(keptPlane) && StateLineNow().Any(part => part.StartsWith("Slice")) && SurfacesAreClipped);
            GoToBookmark(fromBefore.Id);
            await ViewSettled();
            Check("bookmarks: one made before slices were kept leaves the slice as it is", _section != null && _section.Equals(keptPlane));
            GoToBookmark(wholeMark.Id);
            await ViewSettled();
            Check("bookmarks: going to one kept with no slice takes the slice away", _section == null && _meshes.All(m => m.MaterialOverride is not ShaderMaterial));
            SelectInList(box.SpecimenId);
            await Frames(3);
            bool boxHasNoSection = _specimenOnShow?.Id == box.SpecimenId && _section == null;
            GoToBookmark(cutMark.Id);
            await Frames(3);
            await ViewSettled();
            await SectionLaid();
            Check("bookmarks: from another scan, the slice is laid once its scan is on show", boxHasNoSection && _specimenOnShow?.Id == ball.SpecimenId && _section != null && _section.Equals(keptPlane));
            SelectInList(box.SpecimenId);
            await Frames(3);
            Check("slice: it belongs to its scan: another scan is shown whole", _specimenOnShow?.Id == box.SpecimenId && _section == null && !_sectionBox.Visible && _meshes.All(m => m.MaterialOverride is not ShaderMaterial) && DrawnAidsUnder(_subject!) == 0);
            SelectInList(ball.SpecimenId);
            await Frames(3);
            Check("slice: and coming back to the first scan, it is whole too, drawn by its own material", _specimenOnShow?.Id == ball.SpecimenId && _section == null && _meshes.All(m => m.MaterialOverride is not ShaderMaterial));
            _bookmarks.Remove(new[] { cutMark.Id, wholeMark.Id });
            _bookmarks.Remove(new[] { shellMark.Id, fromBefore.Id });
            SaveBookmarks();
            _bookmarksPanel.Show(_bookmarks);

            Bookmark orphan = _bookmarks.Add("A scan that has gone", "no_such_scan", new double[] { 0, 0, 0, 1 }, 50, new double[] { 0, 0, 0 });
            Check("bookmarks: a bookmark whose scan is no longer here says so and changes nothing else", !GoToBookmark(orphan.Id) && _subjectLabel.Contains("no longer here"));
            _bookmarks.Remove(orphan.Id);
            _bookmarksPanel.Show(_bookmarks);

            // ---- Bookmarks, as a person uses them: with the pointer, the keys, folders and files.
            SetLeftShown(LeftBookmarks, true);
            await Frames(2);
            Tree marks = _bookmarksPanel.List;
            TreeItem? MarkRow(string id)
            {
                TreeItem? Find(TreeItem? item)
                {
                    for (; item != null; item = item.GetNext())
                    {
                        if (item.GetMetadata(0).AsString() == id) return item;
                        if (Find(item.GetFirstChild()) is { } below) return below;
                    }
                    return null;
                }
                return Find(marks.GetRoot()?.GetFirstChild());
            }
            // A real press and release of the mouse on a markRowItem of the list, as the window would deliver it.
            async Task ClickMark(string id, bool control = false, MouseButton button = MouseButton.Left)
            {
                if (MarkRow(id) is not { } markRowItem) return;
                marks.ScrollToItem(markRowItem);
                await Frames(2);
                Rect2 markRect = marks.GetItemAreaRect(markRowItem, 0);
                Vector2 markLocal = markRect.Position + new Vector2(Mathf.Min(markRect.Size.X / 2f, 70f), markRect.Size.Y / 2f);
                if (marks.GetItemAtPosition(markLocal) != markRowItem) markLocal -= marks.GetScroll();
                Vector2 markAt = marks.GlobalPosition + markLocal;
                foreach (bool markPressed in new[] { true, false })
                    GetViewport().PushInput(new InputEventMouseButton
                    {
                        ButtonIndex = button, Pressed = markPressed, Position = markAt, GlobalPosition = markAt, CtrlPressed = control,
                        ButtonMask = !markPressed ? 0 : button == MouseButton.Left ? MouseButtonMask.Left : MouseButtonMask.Right,
                    }, inLocalCoords: true);
                await Frames(3);
            }

            SelectInList(ball.SpecimenId);
            await Frames(3);
            _rig.OrbitBy(new Vector2(90f, 30f));
            await ViewSettled();
            Bookmark? markOne = AddBookmark();
            Quaternion markOneTurn = _rig.Orientation;
            SelectInList(box.SpecimenId);
            await Frames(3);
            _rig.OrbitBy(new Vector2(-60f, 80f));
            await ViewSettled();
            Bookmark? markTwo = AddBookmark();
            Quaternion markTwoTurn = _rig.Orientation;
            await Frames(3);
            await ClickMark(markOne!.Id);
            await ViewSettled();
            Check("bookmarks: a click on one in the list goes to its scan and its view",
                _specimenOnShow?.Id == ball.SpecimenId && _rig.Orientation.AngleTo(markOneTurn) < 0.01f && _bookmarksPanel.SelectedId == markOne.Id);
            await ClickMark(markTwo!.Id);
            await ViewSettled();
            await ClickMark(markOne.Id);
            await ViewSettled();
            bool markThirdClick = _specimenOnShow?.Id == ball.SpecimenId && _rig.Orientation.AngleTo(markOneTurn) < 0.01f;
            await ClickMark(markTwo.Id);
            await ViewSettled();
            Check("bookmarks: click after click keeps working, to and fro between scans",
                markThirdClick && _specimenOnShow?.Id == box.SpecimenId && _rig.Orientation.AngleTo(markTwoTurn) < 0.01f && _bookmarksPanel.SelectedId == markTwo.Id);
            await ClickMark(markOne.Id, control: true);
            Check("bookmarks: a click with Ctrl held chooses another as well, without going to it",
                _specimenOnShow?.Id == box.SpecimenId && _bookmarksPanel.SelectedIds.Count == 2 && _bookmarksPanel.StatusText.Contains("2 chosen"));
            _bookmarksPanel.Select(markTwo.Id);
            await Frames(2);
            await ClickMark(markOne.Id, button: MouseButton.Right);
            bool markMenuOpen = _bookmarksPanel.MenuIsOpen && _bookmarksPanel.SelectedIds.SequenceEqual(new[] { markOne.Id });
            List<(int Id, string Text, bool Available)> markMenu = _bookmarksPanel.MenuNow();
            _bookmarksPanel.CloseMenu();
            await Frames(2);
            Check("bookmarks: a right-click opens a menu for the bookmark, without going to it",
                markMenuOpen && _specimenOnShow?.Id == box.SpecimenId && markMenu.Any(m => m.Text == "Go to it" && m.Available) && markMenu.Any(m => m.Text == "Note…")
                && markMenu.Any(m => m.Text == "Colour") && markMenu.Any(m => m.Text == "Number key") && markMenu.Any(m => m.Text == "Move to") && markMenu.Any(m => m.Text == "Update to the view on show"));

            // Showing a scan twice must not read it twice: the one put away comes back as it was.
            SelectInList(ball.SpecimenId);
            await Frames(3);
            Node3D? ballNode = _subject;
            string ballScanFile = ScanFileOf(_pack!, _pack!.Specimens.First(x => x.Id == ball.SpecimenId));
            SelectInList(box.SpecimenId);
            await Frames(3);
            bool ballWasKept = _scanCache.Holds(ballScanFile) && _subject != ballNode;
            await ClickMark(markOne.Id);
            await ViewSettled();
            Check("scans: one looked at lately is kept ready, and coming back to it shows the same one without reading its file again",
                ballWasKept && _subject == ballNode && ballNode != null && _meshes.Count > 0 && !_scanCache.Holds(ballScanFile));
            Check("scans: one kept ready can still be clicked on", TryPick(GetViewport().GetVisibleRect().Size / 2f, out _, out _));
            SelectInList(box.SpecimenId);
            await Frames(3);
            File.SetLastWriteTimeUtc(ballScanFile, System.DateTime.UtcNow.AddMinutes(5));
            SelectInList(ball.SpecimenId);
            await Frames(3);
            Check("scans: one whose file has changed since is read again", _subject != null && _subject != ballNode && _specimenOnShow?.Id == ball.SpecimenId);

            // Large scans are read in the background, so the window stays live. Every scan is treated as large here.
            long backgroundFrom = _backgroundLoadFrom;
            _backgroundLoadFrom = 0;
            _scanCache.Clear();
            SelectInList(box.SpecimenId);
            bool scanWaiting = ScanIsLoading && _subject == null && _titleLabel.Text.Contains("Femur") && _statusLabel.Text.Contains("Reading the scan") && !_bookmarksPanel.CanAdd;
            await ScanShown();
            Check("scans: a large scan is read in the background; meanwhile the window says what it is reading",
                scanWaiting && !ScanIsLoading && _specimenOnShow?.Id == box.SpecimenId && _subject != null && _modelPanel.Model?.Specimen.Id == box.SpecimenId);
            Check("scans: one read in the background can be clicked on", TryPick(GetViewport().GetVisibleRect().Size / 2f, out _, out _));
            _scanCache.Clear();
            bool markSent = GoToBookmark(markOne.Id);
            bool markNotYet = _subject == null && ScanIsLoading;
            await ScanShown();
            await ViewSettled();
            Check("bookmarks: going to one whose scan has to be read shows the scan when it is ready, already turned as the bookmark keeps it",
                markSent && markNotYet && _specimenOnShow?.Id == ball.SpecimenId && _rig.Orientation.AngleTo(markOneTurn) < 0.01f);
            _scanCache.Clear();
            SelectInList(box.SpecimenId);
            SelectInList(ball.SpecimenId);
            SelectInList(box.SpecimenId);
            await ScanShown();
            for (int i = 0; i < 600 && _scanLoads.Count > 0; i++) await Frames(1);
            Check("scans: choosing another while one is being read shows only the last chosen; the others are kept ready",
                _specimenOnShow?.Id == box.SpecimenId && _scanCache.Holds(ballScanFile) && _scanLoads.Count == 0);
            SelectInList(ball.SpecimenId);
            Check("scans: and going to one of those is immediate", !ScanIsLoading && _specimenOnShow?.Id == ball.SpecimenId && _subject != null);
            SelectInList(box.SpecimenId);
            ShowTestShape();
            await ScanShown();
            await Frames(3);
            Check("scans: showing something else while a scan is being read is not undone when the scan arrives", _specimenOnShow == null && _subjectLabel.Contains("Test shape"));
            _backgroundLoadFrom = backgroundFrom;

            // Keys: Ctrl+D keeps the view; Ctrl+number goes to the bookmark given that number; Page Down and Page Up step through.
            void Press(Key code, bool control = false) => _UnhandledKeyInput(new InputEventKey { Keycode = code, Pressed = true, CtrlPressed = control });
            SelectInList(box.SpecimenId);
            await Frames(3);
            int marksBefore = _bookmarks.Bookmarks.Count;
            Press(Key.D, control: true);
            Bookmark markThree = _bookmarks.Bookmarks[^1];
            Check("bookmarks: Ctrl+D keeps the view on show", _bookmarks.Bookmarks.Count == marksBefore + 1 && markThree.Scan == box.SpecimenId && _bookmarksPanel.SelectedId == markThree.Id);
            _bookmarksPanel.Select(markOne.Id);
            bool markKeyed = _bookmarksPanel.SetKeySelected(2);
            Press(Key.Key2, control: true);
            await ViewSettled();
            Check("bookmarks: a number key can be given to one, and Ctrl with that number goes to it",
                markKeyed && markOne.Key == 2 && _specimenOnShow?.Id == ball.SpecimenId && _rig.Orientation.AngleTo(markOneTurn) < 0.01f);
            Press(Key.Pagedown);
            await ViewSettled();
            string afterNext = _bookmarkAt;
            Press(Key.Pageup);
            await ViewSettled();
            Check("bookmarks: Page Down and Page Up go to the next and the previous in the list",
                afterNext == _bookmarks.Neighbour(markOne.Id, forward: true)!.Id && _bookmarkAt == markOne.Id && _specimenOnShow?.Id == ball.SpecimenId);

            // Folders, several markAt once, dragging, searching, and taking changes back.
            BookmarkFolder chestFolder = _bookmarksPanel.NewFolder("Chest");
            _bookmarksPanel.SelectMany(new[] { markOne.Id, markThree.Id });
            bool markInFolder = _bookmarksPanel.MoveSelectedTo(chestFolder.Id);
            Check("bookmarks: several can be chosen and put into a folder together",
                markInFolder && markOne.Folder == chestFolder.Id && markThree.Folder == chestFolder.Id && markTwo.Folder == "" && MarkRow(markOne.Id)?.GetParent() == MarkRow(chestFolder.Id));
            bool markDropped = _bookmarksPanel.DropOn(new[] { markTwo.Id }, markOne.Id, -1);
            Check("bookmarks: one dragged onto the upper half of another lands in front of it, in the same folder",
                markDropped && _bookmarks.In(chestFolder.Id).Select(x => x.Id).SequenceEqual(new[] { markTwo.Id, markOne.Id, markThree.Id }));
            bool markOut = _bookmarksPanel.DropOn(new[] { markTwo.Id, markThree.Id }, "", 0);
            Check("bookmarks: dragged to the empty part of the list, they leave the folder",
                markOut && markTwo.Folder == "" && markThree.Folder == "" && _bookmarks.In(chestFolder.Id).Count() == 1);
            // A drag with the mouse: a real press on one row and real movement begin it. Where it is let go is
            // then told to the list directly, because a test run has no pointer whose place the window could ask for.
            string dragDetail = "";
            async Task<bool> DragMark(string id, string onto)
            {
                if (MarkRow(id) is not { } fromRow || MarkRow(onto) is not { } toRow) return false;
                Vector2 Spot(TreeItem item)
                {
                    Rect2 area = marks.GetItemAreaRect(item, 0);
                    Vector2 spot = area.Position + new Vector2(Mathf.Min(area.Size.X / 2f, 70f), area.Size.Y / 2f);
                    if (marks.GetItemAtPosition(spot) != item) spot -= marks.GetScroll();
                    return spot;
                }
                Vector2 from = marks.GlobalPosition + Spot(fromRow), to = marks.GlobalPosition + Spot(toRow);
                GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = from, GlobalPosition = from, ButtonMask = MouseButtonMask.Left }, inLocalCoords: true);
                await Frames(1);
                Vector2 last = from;
                for (int step = 1; step <= 8; step++)
                {
                    Vector2 here = from.Lerp(to, step / 8f);
                    GetViewport().PushInput(new InputEventMouseMotion { Position = here, GlobalPosition = here, Relative = here - last, ButtonMask = MouseButtonMask.Left }, inLocalCoords: true);
                    last = here;
                    await Frames(1);
                }
                bool began = GetViewport().GuiIsDragging() && GetViewport().GuiGetDragData().AsString().EndsWith(":" + id);
                Variant carried = GetViewport().GuiGetDragData();
                // In a short list the row to drop on may have gone out of sight while the drag crossed the list: bring it back, as a person would by holding the drag at the list's edge.
                marks.ScrollToItem(toRow);
                await Frames(2);
                bool allowed = began && marks._CanDropData(Spot(toRow), carried);
                GetViewport().GuiCancelDrag();
                dragDetail = $"dragging {began}, carrying '{carried}', may drop {allowed}, folder '{onto}' at {Spot(toRow)} scrolled {marks.GetScroll()}, drop mode once the drag ended {marks.DropModeFlags}";
                if (allowed) marks._DropData(Spot(toRow), carried);
                GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = to, GlobalPosition = to }, inLocalCoords: true);
                await Frames(4);
                return allowed;
            }
            string onShowBeforeDrag = _specimenOnShow?.Id ?? "";
            _bookmarksPanel.Select(markTwo.Id);
            await Frames(2);
            bool dragBegan = await DragMark(markTwo.Id, chestFolder.Id);
            Check($"bookmarks: dragged with the mouse onto a folder, one goes into it, and the drag does not go to the bookmark ({dragDetail}; dropped {_bookmarksPanel.LastDrop}; in the folder {_bookmarks.In(chestFolder.Id).Count()}; on show {_specimenOnShow?.Id})",
                dragBegan && markTwo.Folder == chestFolder.Id && _bookmarks.In(chestFolder.Id).Count() == 2 && MarkRow(markTwo.Id)?.GetParent() == MarkRow(chestFolder.Id)
                && (_specimenOnShow?.Id ?? "") == onShowBeforeDrag && _bookmarksPanel.CanUndo);
            _bookmarksPanel.Undo();
            Check("bookmarks: and Undo puts it back where it was", markTwo.Folder == "" || _bookmarks.Find(markTwo.Id)!.Folder == "");
            markTwo = _bookmarks.Find(markTwo.Id)!;
            markThree = _bookmarks.Find(markThree.Id)!;
            markOne = _bookmarks.Find(markOne.Id)!;
            chestFolder = _bookmarks.FindFolder(chestFolder.Id)!;
            await Snapshot("bookmarks-2-folders");
            _bookmarksPanel.SetSearch("chest");
            int foundChest = _bookmarksPanel.RowCount;
            _bookmarksPanel.SetSearch("femur");
            int foundFemurs = _bookmarksPanel.RowCount;
            _bookmarksPanel.SetSearch("no such thing");
            int foundNone = _bookmarksPanel.RowCount;
            _bookmarksPanel.SetSearch("");
            Check("bookmarks: the search box finds them by folder, by bone or by name", foundChest == 1 && foundFemurs == _bookmarks.Bookmarks.Count(x => x.Scan == box.SpecimenId) && foundFemurs >= 2 && foundNone == 0
                && _bookmarksPanel.RowCount == _bookmarks.Bookmarks.Count);
            int markCount = _bookmarks.Bookmarks.Count;
            _bookmarksPanel.SelectMany(new[] { markTwo.Id, markThree.Id });
            _bookmarksPanel.DeleteSelected();
            bool markDeleted = _bookmarks.Bookmarks.Count == markCount - 2 && _bookmarksPanel.CanUndo;
            bool markUndone = _bookmarksPanel.Undo();
            Check("bookmarks: several can be deleted at once, and Undo brings them back, in the file too",
                markDeleted && markUndone && _bookmarks.Bookmarks.Count == markCount && _bookmarks.Find(markTwo.Id) != null && BookmarkList.Load(bookmarksFile, out _).Bookmarks.Count == markCount
                && _bookmarksPanel.CanRedo);
            Check("bookmarks: Redo deletes them again, and Undo once more restores them",
                _bookmarksPanel.Redo() && _bookmarks.Bookmarks.Count == markCount - 2 && _bookmarksPanel.Undo() && _bookmarks.Bookmarks.Count == markCount);
            markTwo = _bookmarks.Find(markTwo.Id)!;
            markThree = _bookmarks.Find(markThree.Id)!;
            markOne = _bookmarks.Find(markOne.Id)!;
            _bookmarksPanel.Select(markTwo.Id);
            _bookmarksPanel.DuplicateSelected();
            Bookmark markCopy = _bookmarks.Bookmarks.First(x => x.Name == markTwo.Name + " copy");
            _bookmarksPanel.SetNoteFor(markCopy.Id, "The linea aspera runs down the back");
            _bookmarksPanel.Select(markCopy.Id);
            _bookmarksPanel.SetColourSelected(Bones.Ui.BookmarksPanel.Palette[2].Hex);
            _bookmarksPanel.SetSearch("linea");
            Check("bookmarks: a copy can be made, given a note and a colour, and found by its note",
                markCopy.Note.StartsWith("The linea") && markCopy.Colour == "#ff5a5f" && _bookmarksPanel.RowCount == 1 && BookmarkList.SameView(markCopy, markTwo));
            _bookmarksPanel.SetSearch("");
            SelectInList(ball.SpecimenId);
            await Frames(3);
            _rig.OrbitBy(new Vector2(200f, 0f));
            await ViewSettled();
            _bookmarksPanel.Select(markCopy.Id);
            bool markPointed = _bookmarksPanel.ReplaceSelected();
            Check("bookmarks: one can be updated to the scan and view on show, keeping its name and note",
                markPointed && markCopy.Scan == ball.SpecimenId && Mathf.Abs((float)markCopy.Orientation[3] - _rig.Orientation.W) < 1e-4f && markCopy.Note.StartsWith("The linea") && markCopy.Name.EndsWith("copy"));
            _bookmarksPanel.SortAll(BookmarkOrder.Name);
            List<string> looseMarks = _bookmarks.In("").Select(x => x.Name).ToList();
            Check("bookmarks: the list can be sorted by name", looseMarks.SequenceEqual(looseMarks.OrderBy(x => x, NaturalOrder.Instance)) && looseMarks.Count >= 3);
            await Snapshot("bookmarks-3-managed");

            // Sharing: markSaved to a file, and markBrought in again.
            string shareFile = Path.Combine(project, "shared-bookmarks.json");
            _bookmarksPanel.SelectMany(new[] { markOne.Id, markCopy.Id });
            bool markSaved = _bookmarksPanel.ExportTo(shareFile);
            _bookmarksPanel.SelectMany(new[] { markOne.Id, markCopy.Id });
            _bookmarksPanel.DeleteSelected();
            int afterDelete = _bookmarks.Bookmarks.Count;
            BookmarkImport markBrought = _bookmarksPanel.ImportFrom(shareFile);
            Check("bookmarks: the chosen ones can be saved to a file and brought in again, folder and note included",
                markSaved && markBrought is { Ok: true, Added: 2 } && _bookmarks.Bookmarks.Count == afterDelete + 2 && _bookmarks.Bookmarks.Any(x => x.Note.StartsWith("The linea"))
                && _bookmarks.In(chestFolder.Id).Count() == 1 && _bookmarksPanel.ImportFrom(shareFile) is { Added: 0, AlreadyHere: 2 });

            // Pictures: taken when a bookmark is made, where there is a window to take them from.
            SelectInList(box.SpecimenId);
            await Frames(3);
            Bookmark markPictured = AddBookmark()!;
            string pictureFile = BookmarkPictures.FileFor(bookmarksFile, markPictured.Id);
            // The picture is drawn and written a frame or two after the bookmark is made.
            for (int i = 0; i < 300 && DisplayServer.GetName() != "headless" && !File.Exists(pictureFile); i++) await Frames(1);
            await Frames(2);
            if (DisplayServer.GetName() == "headless")
                Check("bookmarks: with no window to take a picture from, a bookmark is simply kept without one", !File.Exists(pictureFile) && BookmarkPicture(markPictured.Id) == null);
            else
                Check("bookmarks: a small picture of the view is kept with a new bookmark and shown in the list",
                    File.Exists(pictureFile) && BookmarkPicture(markPictured.Id) is { } smallPicture && smallPicture.GetWidth() == 320 && smallPicture.GetHeight() == 240 && MarkRow(markPictured.Id)?.GetIcon(0) != null);
            await Snapshot("bookmarks-4-pictures");
            _bookmarksPanel.ShowPictures = false;
            bool picturesHidden = MarkRow(markPictured.Id)?.GetIcon(0) == null;
            _bookmarksPanel.ShowPictures = true;
            Check("bookmarks: the pictures can be left out of the list", picturesHidden);

            // Pictures of the view and the six-view sheet (V-50, V-51): drawn off the screen, the window's view untouched.
            await ViewSettled();
            Transform3D eyeBeforePictures = _rig.Camera.GlobalTransform;
            int nodesBeforePictures = GetChildCount();
            Image? viewPicture = await PictureOfTheView(new PictureOptions(new Vector2I(640, 480), PictureBackground.White, ScaleBar: true, Caption: true));
            Image? clearPicture = await PictureOfTheView(new PictureOptions(new Vector2I(320, 240), PictureBackground.Clear, ScaleBar: false, Caption: false));
            Image? sixSheet = await SixViewSheetImage(new PictureOptions(new Vector2I(1200, 800), PictureBackground.Black, ScaleBar: true, Caption: true));
            await Frames(2);
            if (DisplayServer.GetName() == "headless")
                Check("pictures: with no window to draw with, no picture of the view or six-view sheet is made, and nothing is left behind",
                    viewPicture == null && clearPicture == null && sixSheet == null && GetChildCount() == nodesBeforePictures);
            else
            {
                // How many pixels in a part of a picture differ from a colour (every second pixel looked at).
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
                Check("pictures (V-50): a picture of the view is the size asked for, white where there is no bone, with the bone drawn in its middle",
                    viewPicture is { } shownPicture && shownPicture.GetWidth() == 640 && shownPicture.GetHeight() == 480
                    && shownPicture.GetPixel(2, 2).IsEqualApprox(Colors.White) && SomethingIn(shownPicture, new Rect2I(160, 60, 320, 260), Colors.White) > 200);
                int footWords = viewPicture == null ? 0 : SomethingIn(viewPicture, new Rect2I(0, 400, 640, 80), Colors.White);
                Check($"pictures (V-50): the strip at its foot carries the scale bar and the caption ({footWords} pixels of ink)", footWords > 100);
                Check("pictures (V-50): on a clear background, the corners are clear and the bone is not",
                    clearPicture is { } seeThrough && seeThrough.GetWidth() == 320 && seeThrough.GetPixel(1, 1).A < 0.02f
                    && Enumerable.Range(0, 40).Any(i => seeThrough.GetPixel(100 + i * 3, 120).A > 0.9f));
                int sheetCellsDrawn = 0;
                if (sixSheet is { } sheetPicture && sheetPicture.GetWidth() == 1200 && sheetPicture.GetHeight() == 800)
                    for (int cell = 0; cell < 6; cell++)
                    {
                        // The middle of each of the six cells, three over three, above the foot.
                        int x = 60 + (cell % 3) * 370, y = cell < 3 ? 110 : 390;
                        if (SomethingIn(sheetPicture, new Rect2I(x + 70, y, 220, 150), Colors.Black) > 30) sheetCellsDrawn++;
                    }
                Check($"pictures (V-51): the six-view sheet is the size asked for, with a view of the scan in each of its six cells ({sheetCellsDrawn} of 6)", sheetCellsDrawn == 6);
                Check("pictures: the window's eye did not move while they were made, and nothing was left behind",
                    _rig.Camera.GlobalTransform.IsEqualApprox(eyeBeforePictures) && GetChildCount() == nodesBeforePictures);
                if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--screenshots="))?["--screenshots=".Length..] is { Length: > 0 } pictureFolder)
                {
                    SavePicture(viewPicture, System.IO.Path.Combine(pictureFolder, "pictures-1-view.png"));
                    SavePicture(sixSheet, System.IO.Path.Combine(pictureFolder, "pictures-2-six-views.png"));
                }
            }

            // The window of choices that This scan's two lines open (B5): its sizes, background, scale bar and caption, then saving.
            bool pictureLineOn = _bar.LinesOf(MenuThisScan).Single(l => l.Id == BarPicture) is { Disabled: false } && _bar.LinesOf(MenuThisScan).Single(l => l.Id == BarSheet) is { Disabled: false };
            BarChosen(BarPicture);
            await Frames(2);
            bool pictureWindowOpen = _pictureWindow is { Visible: true } && !_pictureForSheet && _pictureSizes.Count == 4 && _pictureSizes.ButtonAt(0).Text.EndsWith("(the view)")
                && _pictureBackgrounds.Count == 4 && _pictureBar.ButtonPressed && _pictureCaption.ButtonPressed && _pictureWindow.Title == "Save a picture of the view";
            await Snapshot("pictures-3-window");
            _pictureSizes.ButtonAt(2).EmitSignal(BaseButton.SignalName.Pressed);
            _pictureBackgrounds.ButtonAt(2).EmitSignal(BaseButton.SignalName.Pressed);
            _pictureCaption.ButtonPressed = false;
            PictureOptions chosenPicture = PictureChoices();
            bool choicesTaken = chosenPicture.Size == new Vector2I(3000, 2000) && chosenPicture.Background == PictureBackground.Black && chosenPicture.ScaleBar && !chosenPicture.Caption;
            string savedPictureFile = ProjectSettings.GlobalizePath("user://selftest-picture");
            bool pictureSaved = await SavePictureTo(savedPictureFile);
            bool pictureFileThere = File.Exists(savedPictureFile + ".png");
            bool madeAsSaid = DisplayServer.GetName() == "headless" ? !pictureSaved && _lastNotice.StartsWith("Could not save the picture")
                : pictureSaved && pictureFileThere && Image.LoadFromFile(savedPictureFile + ".png") is { } loaded && loaded.GetWidth() == 3000 && loaded.GetHeight() == 2000 && _lastNotice.StartsWith("Saved the picture");
            if (pictureFileThere) File.Delete(savedPictureFile + ".png");
            BarChosen(BarSheet);
            await Frames(2);
            bool sheetWindow = _pictureWindow is { Visible: true } && _pictureForSheet && _pictureSizes.Count == 3 && _pictureSizes.ButtonAt(0).Text == "3000 × 2000"
                && _pictureBackgrounds.On == 2 && !_pictureCaption.ButtonPressed && _pictureWindow.Title == "Six views on one sheet";
            _pictureWindow?.Hide();
            bool copyLine = _bar.LinesOf(MenuThisScan).Any(l => l.Id == BarCopyView && !l.Disabled);
            bool copied = await CopyViewToClipboard();
            bool copyAsSaid = DisplayServer.GetName() == "headless" ? !copied && _lastNotice.StartsWith("The picture of the view could not be made")
                : OS.GetName() == "Windows" ? copied == _lastNotice.StartsWith("Copied a picture of the view") : !copied && _lastNotice.StartsWith("Copying a picture works on Windows");
            Check($"pictures (V-50): This scan › Copy a picture of the view makes the view as it is and puts it on the clipboard on Windows; elsewhere, or with no window, it says why not ({_lastNotice.Split('.')[0]})", copyLine && copyAsSaid);
            _pictureCaptionChosen = true;
            _pictureBackgroundChosen = PictureBackground.White;
            _pictureSizeChosen = 1;
            Check($"pictures: This scan's two lines open a window of choices (sizes, the view's own first; background; scale bar; caption) that keeps what was chosen, and Save… makes it at that size ({(DisplayServer.GetName() == "headless" ? "with no window to draw with, it says it could not" : "a file 3000 × 2000")}) (lines {pictureLineOn}, open {pictureWindowOpen}, choices {choicesTaken}, made {madeAsSaid}, sheet {sheetWindow})",
                pictureLineOn && pictureWindowOpen && choicesTaken && madeAsSaid && sheetWindow);

            // One panel at a time on the left edge (D-188): the Skeleton takes the bookmarks' place, and they come back.
            float tallMarks = _bookmarksPanel.Size.Y;
            SetViewPart(ViewPartNamed("Skeleton"), true);
            await Frames(3);
            bool skeletonInstead = SkeletonShown && !_bookmarksPanel.IsVisibleInTree() && _tree.IsVisibleInTree() && _leftDock.Title == "Skeleton" && _leftDock.Subtitle.Text.Contains("scanned");
            SetViewPart(ViewPartNamed("Bookmarks"), true);
            await Frames(3);
            bool marksAgain = BookmarksShown && _bookmarksPanel.IsVisibleInTree() && !_tree.IsVisibleInTree() && _leftDock.Title == "Bookmarks" && _leftDock.Subtitle.Text.Contains("bookmark");
            SetViewPart(ViewPartNamed("Bookmarks"), false);
            await Frames(2);
            bool marksToRail = _leftDock.Collapsed && _leftRail.IsVisibleInTree() && !_bookmarksPanel.IsVisibleInTree();
            SetViewPart(ViewPartNamed("Bookmarks"), true);
            await Frames(2);
            Check($"bookmarks: a full panel of the left edge ({tallMarks:0} px tall); the View menu's Skeleton line puts the Skeleton in their place and Bookmarks brings them back; unticked, they fold to the rail (skeleton {skeletonInstead}, back {marksAgain}, folded {marksToRail})",
                tallMarks > 400f && skeletonInstead && marksAgain && marksToRail && BookmarksShown);

            // The right-click menu and the "More" menu are used again and again: their submenus must still be there each time.
            string markMenuRow = _bookmarks.Bookmarks.FirstOrDefault()?.Id ?? "";
            string markMenusLast = markMenuRow.Length > 0 ? "" : "no bookmark to try it on";
            for (int markTime = 0; markTime < 4 && markMenusLast.Length == 0; markTime++)
            {
                _bookmarksPanel.Select(markMenuRow);
                await Frames(2);
                await ClickMark(markMenuRow, button: MouseButton.Right);
                if (!_bookmarksPanel.MenuIsOpen) markMenusLast = $"time {markTime + 1}: the menu did not open";
                else if (!_bookmarksPanel.SubmenusAreAlive) markMenusLast = $"time {markTime + 1}: a submenu had gone";
                _bookmarksPanel.CloseMenu();
                await Frames(2);
            }
            Check("bookmarks: the right-click menu opens whole every time, however often it is used" + (markMenusLast.Length > 0 ? $" ({markMenusLast})" : ""), markMenusLast.Length == 0);
            SetLeftShown(LeftSkeleton, true);
            await Frames(2);

            // ---- Scale: a scan whose units nobody has confirmed says so wherever a size is shown.
            _scaleWarnings = true;
            bool? authoringBefore = _authoringOverride;
            _authoringOverride = true;
            _scaleWarningHidden.Clear();
            SelectInList(box.SpecimenId);
            await Frames(3);
            ModelScale? boxScale = ScaleOnShow();
            _rulersButton.ButtonPressed = true;
            await Frames(3);
            _rulers.WorkOutScale(out _);
            double shownStepUnconfirmed = _rulers.ShownStep;
            Check("scale: a scan whose file states no units is shown with a warning: the rulers change colour and a button under them says why",
                boxScale is { Confirmed: false } && Measure.ScaleUnconfirmed && _rulers.Unconfirmed && _scaleBadge.Visible
                && _scaleBadge.TooltipText.Contains("cannot be confirmed") && _scaleBadge.TooltipText.Contains(UnitsInFile.Word(boxScale.Units))
                && (DisplayServer.GetName() == "headless" || _rulers.InkDrawn == Rulers.WarningInk));
            Check("scale: every figure shown for it carries the mark", Measure.Show(10).EndsWith(Measure.UnconfirmedMark) && Measure.ShowArea(10).EndsWith(Measure.UnconfirmedMark));
            await Snapshot("scale-1-unconfirmed");
            OpenScaleWindow();
            await Frames(2);
            bool windowSays = _scaleWindow is { Visible: true } && _scaleStatus.Text.Contains("Not confirmed") && _scaleUnits.ItemCount == 4
                && _scaleUnits.GetItemText(0).Contains("longest side") && !_scaleUnits.GetItemText(0).Contains("?") && !_scaleConfirm.Disabled && !_scaleHide.Disabled;
            await Snapshot("scale-2-window");
            Check("scale: the window says it is not confirmed and offers each unit with the size it would give", windowSays);
            _scaleHide.ButtonPressed = true;
            bool putAway = !Measure.ScaleUnconfirmed && !_rulers.Unconfirmed && !_scaleBadge.Visible && !Measure.Show(10).Contains("?") && _scaleWarningHidden.Contains(box.SpecimenId)
                && ScaleOnShow() is { Confirmed: false };
            _scaleHide.ButtonPressed = false;
            Check("scale: the warning can be put away for a scan, and brought back; the scan stays unconfirmed", putAway && Measure.ScaleUnconfirmed && _scaleBadge.Visible);
            double worthBefore = Measure.ModelScale;
            string otherUnits = UnitsInFile.ShortName(boxScale!.ImportedAs) == "cm" ? "mm" : "cm";
            double expected = ImportRules.MillimetresPer(otherUnits) / ImportRules.MillimetresPer(boxScale.ImportedAs);
            bool confirmed = ConfirmScale(otherUnits);
            _rulers.WorkOutScale(out _);
            ModelSettings onDisk = ModelSettingsStore.Load(ModelSettingsStore.PathFor(_pack!.DirectoryOf(_specimenOnShow!), _specimenOnShow!), out _);
            Check("scale: a person can confirm other units; every size then follows them, the warning goes, and it is saved with the model",
                confirmed && worthBefore == 1.0 && System.Math.Abs(Measure.ModelScale - expected) < 1e-9 && !Measure.ScaleUnconfirmed && !_scaleBadge.Visible && !_rulers.Unconfirmed
                && Measure.Show(10) == Measure.Show(10 * expected, Measure.Unit) && onDisk.Scale is { ConfirmedBy: ModelScale.ByPerson } && onDisk.Scale.Units == otherUnits
                && onDisk.Scale.ImportedAs == boxScale.ImportedAs && _scaleStatus.Text.Contains("Confirmed by a person"));
            Check("scale: the rulers measure by the corrected units",
                System.Math.Abs(_rulers.ShownStep - _rulers.Step * expected / Measure.MillimetresPer(Measure.Unit)) < 1e-6
                && System.Math.Abs(_rulers.ShownStep / shownStepUnconfirmed - expected) < 1e-6);
            bool undone = _modelPanel.Undo();
            await Frames(2);
            Check("scale: Undo takes the confirmation back, and the warning returns",
                undone && ScaleOnShow() is { Confirmed: false } && Measure.ModelScale == 1.0 && Measure.ScaleUnconfirmed && _scaleBadge.Visible);
            _scaleWindow!.Hide();
            // Someone who is not preparing the collection can put the warning away but not settle the units.
            _authoringOverride = false;
            SelectInList(ball.SpecimenId);
            await Frames(2);
            SelectInList(box.SpecimenId);
            await Frames(2);
            bool mayNot = !MaySettleScale() && !ConfirmScale("cm") && Measure.ScaleUnconfirmed;
            OpenScaleWindow();
            await Frames(2);
            mayNot &= _scaleConfirm.Disabled && _scaleUnits.Disabled && !_scaleHide.Disabled && _scaleWho.Text.Contains("Only the people who prepare the collection");
            _scaleWindow.Hide();
            Check("scale: a student cannot settle the units of a scan in the collection, only put the warning away", mayNot);
            _authoringOverride = authoringBefore;
            ShowTestShape();
            Check("scale: with no scan on show there is no warning and sizes are plain", !Measure.ScaleUnconfirmed && Measure.ModelScale == 1.0 && !_scaleBadge.Visible && !_rulers.Unconfirmed);
            _rulersButton.ButtonPressed = false;
            _scaleWarnings = false;

            // ---- Opening on the scan last looked at.
            SelectInList(ball.SpecimenId);
            await Frames(2);
            string lastSeen = _lastScan;
            ShowTestShape();
            bool reopened = ShowScanIfHere(lastSeen);
            Check("start: the scan last looked at is remembered and opened again; one that has gone is not",
                lastSeen == ball.SpecimenId && reopened && _specimenOnShow?.Id == ball.SpecimenId && !ShowScanIfHere("no_such_scan") && !ShowScanIfHere(""));

            // ---- R-50: a scan opens as it was last left (View › Open each scan as I left it), or at its starting view.
            _lastViews.Clear();
            _openAsLeft = true;
            SelectInList(ball.SpecimenId);
            await Frames(2);
            Quaternion ballHome = _rig.Orientation;
            float ballHomeDistance = _rig.Distance;
            Quaternion turnedFrom = (ballHome * new Quaternion(Vector3.Up, 0.9f) * new Quaternion(Vector3.Right, 0.4f)).Normalized();
            _rig.GoTo(turnedFrom, ballHomeDistance * 0.7f, _rig.ViewCentre, snap: true);
            await Frames(2);
            Quaternion leftAt = _rig.Orientation;
            float leftDistance = _rig.Distance;
            SelectInList(box.SpecimenId);
            await Frames(2);
            Quaternion boxOpened = _rig.Orientation;
            _rig.ResetView();
            await ViewSettled();
            bool boxNeverSeen = boxOpened.IsEqualApprox(_rig.Orientation) && _lastViews.ContainsKey(ball.SpecimenId);
            SelectInList(ball.SpecimenId);
            await Frames(2);
            bool ballAsLeft = _rig.Orientation.Dot(leftAt) > 0.9999f && Mathf.Abs(_rig.Distance - leftDistance) < leftDistance * 0.01f;
            _bar.FillAll();
            bool tickOn = _bar.LinesOf(MenuView).Single(l => l.Id == BarOpenAsLeft) is { Kind: LineKind.Tick, On: true };
            BarChosen(BarOpenAsLeft);
            SelectInList(box.SpecimenId);
            await Frames(2);
            SelectInList(ball.SpecimenId);
            await Frames(2);
            _bar.FillAll();
            bool ballAtStart = !_openAsLeft && _rig.Orientation.Dot(ballHome) > 0.9999f && _bar.LinesOf(MenuView).Single(l => l.Id == BarOpenAsLeft) is { On: false };
            string keptViews = LastViewsText();
            Dictionary<string, Bones.Ui.BookmarkView> viewsBefore = new(_lastViews);
            ReadLastViews(keptViews);
            bool readBack = _lastViews.Count == viewsBefore.Count && viewsBefore.All(p => _lastViews.TryGetValue(p.Key, out Bones.Ui.BookmarkView? again) && again.Orientation.SequenceEqual(p.Value.Orientation) && again.Distance == p.Value.Distance);
            ReadLastViews("not json");
            bool badRead = _lastViews.Count == 0;
            _lastViews.Clear();
            Check($"start (R-50): with View › Open each scan as I left it ticked, a scan opens as it was last left and one never seen at its starting view; unticked, at its starting view; the views keptViews read back, and a spoilt file reads as none (never seen {boxNeverSeen}, as left {ballAsLeft}, tick {tickOn}, off {ballAtStart}, read {readBack}, spoilt {badRead})",
                boxNeverSeen && ballAsLeft && tickOn && ballAtStart && readBack && badRead);

            // ---- Features written into the model file, for other programs.
            _authoringOverride = true;
            SelectInList(ball.SpecimenId);
            await Frames(3);
            string ballModelFile = ModelFileOnShow();
            int trianglesShown = _meshes.Sum(m => m.Mesh.GetFaces().Length / 3), featuresShown = _modelPanel.AllAnnotations().Count();
            bool plainBefore = _subject!.HasMeta(MeshLoader.NoColourMark);
            if (!EmbedFeaturesNow())
            {
                await WaitForSurface();
                EmbedFeaturesNow();
            }
            List<string> namesInFile = GlbAnnotations.NamesIn(ballModelFile);
            Check($"model file: an editable model's features are written into its .glb, each a named part ({string.Join(", ", namesInFile)})",
                featuresShown > 0 && namesInFile.Count == featuresShown && namesInFile.SequenceEqual(_modelPanel.AllAnnotations().Select(a => a.Name.Trim()))
                && GlbAnnotations.DataIn(ballModelFile).All(d => d.Contains("\"units\":\"millimetres\"")));
            string recordInFile = GlbAnnotations.ModelIn(ballModelFile);
            Check($"model file (D-090): it also carries what is known about the scan (its bone, side, source, licence, views and units), and nothing personal ({recordInFile.Length} characters)",
                recordInFile.Contains($"\"scan\":\"{ball.SpecimenId}\"") && recordInFile.Contains("\"bone\":") && recordInFile.Contains("\"side\":") && recordInFile.Contains("\"views\":{")
                && recordInFile.Contains("\"scale\":{") && recordInFile.Contains($"\"features\":{featuresShown}") && GlbAnnotations.PersonalIn(ballModelFile) == "");
            // A hidden feature is written too, marked hidden.
            Annotation hiddenOne = _modelPanel.Model!.Product.Annotations[0];
            hiddenOne.Shown = false;
            bool hiddenWritten = EmbedFeaturesNow() && GlbAnnotations.NamesIn(ballModelFile).Count == featuresShown && GlbAnnotations.HiddenIn(ballModelFile).SequenceEqual(new[] { hiddenOne.Name.Trim() })
                && GlbAnnotations.ExtensionsIn(ballModelFile).Used.Contains(GlbAnnotations.VisibilityExtension) && GlbAnnotations.ExtensionsIn(ballModelFile).Required.Count == 0;
            hiddenOne.Shown = true;
            bool hiddenThenShown = EmbedFeaturesNow() && GlbAnnotations.HiddenIn(ballModelFile).Count == 0 && GlbAnnotations.ExtensionsIn(ballModelFile).Used.Count == 0;
            Check($"model file (D-090): a hidden feature is written too, marked hidden for programs that can hide a part; shown again, the mark goes (hidden {hiddenWritten}, shown {hiddenThenShown})", hiddenWritten && hiddenThenShown);
            Check("model file: once written, there is nothing to write again until a feature changes", !EmbedFeaturesNow());
            SelectInList(box.SpecimenId);
            await Frames(2);
            SelectInList(ball.SpecimenId);
            await Frames(3);
            Check("model file: opened again, the app shows the bare scan and draws its own features; nothing is doubled, and a scan with no colour is still shown plain",
                _meshes.Sum(m => m.Mesh.GetFaces().Length / 3) == trianglesShown && _modelPanel.AllAnnotations().Count() == featuresShown
                && _subject!.HasMeta(MeshLoader.NoColourMark) == plainBefore && _subject.FindChild(GlbAnnotations.RootName, true, false) == null);
            byte[] packFileBefore = File.ReadAllBytes(ballModelFile);
            _authoringOverride = false;
            SelectInList(ball.SpecimenId);
            await Frames(3);
            string copyFile = Path.Combine(project, "sternum-with-features.glb");
            int ratingBefore = _marks.RatingOf(ball.SpecimenId);
            _marks.Rate(ball.SpecimenId, 3);
            Fact ownFact = _ownFacts.Add(new Fact { Bone = "sternum", Kind = FactKinds.Note, Text = "My own note on the sternum.", Ask = true });
            if (!ExportWithFeatures(copyFile)) await WaitForSurface();
            _marks.Rate(ball.SpecimenId, ratingBefore);
            _ownFacts.Remove(ownFact.Id);
            int ownInCopy = GlbAnnotations.DataIn(copyFile).Count(d => d.Contains("\"own\":true"));
            Check($"save a copy (D-090): a student gets a .glb with every feature in it, theirs marked as theirs ({ownInCopy}), what is known about the scan, and their own rating; the pack's own file is not changed",
                File.Exists(copyFile) && GlbAnnotations.NamesIn(copyFile).Count == _modelPanel.AllAnnotations().Count() && _lastNotice.StartsWith("Saved ")
                && ownInCopy == _modelPanel.Model!.Own.Annotations.Count && GlbAnnotations.ModelIn(copyFile).Contains($"\"scan\":\"{ball.SpecimenId}\"")
                && GlbAnnotations.PersonalIn(copyFile).Contains("\"rating\":3") && _lastNotice.Contains("your own rating")
                && File.ReadAllBytes(ballModelFile).SequenceEqual(packFileBefore));
            Check("save a copy (Stage 10): the person's own facts about the scan's bone go into the copy with their marks, each saying whether to ask about it, and the notice says so",
                GlbAnnotations.PersonalIn(copyFile).Contains("My own note on the sternum.") && GlbAnnotations.PersonalIn(copyFile).Contains("\"ask\":true")
                && _lastNotice.Contains("facts about the bone") && _ownFacts.Facts.Count == 0);
            Check("save a copy: the pack's own file cannot be chosen as the copy", !ExportWithFeatures(ballModelFile) && _lastNotice.Contains("Choose another name"));
            _authoringOverride = true;

            // ---- Removing a scan from the pack (the temporary one): only when building content, and only after being asked.
            string boxFolder = Path.GetDirectoryName(boxSettings)!;
            int scansBefore = _pack!.Specimens.Count;
            _authoringOverride = false;
            SelectInList(box.SpecimenId);
            await Frames(2);
            _modelPanel.AskToRemove();
            _modelPanel.AnswerRemoveQuestion(remove: true);
            Check("remove: a student cannot remove a scan", !_modelPanel.RemoveQuestionIsOpen && _pack!.Specimens.Count == scansBefore && Directory.Exists(boxFolder));
            _authoringOverride = true;
            SelectInList(box.SpecimenId);
            await Frames(2);
            _modelPanel.ShowTab(1);
            _modelPanel.AskToRemove();
            await Frames(2);
            Check("remove: the question names the scan and says what will be deleted and what is kept",
                _modelPanel.RemoveQuestionIsOpen && _modelPanel.RemoveQuestion().Contains(box.SpecimenId) && _modelPanel.RemoveQuestion().Contains("original download under downloads is kept"));
            await Snapshot("remove-1-question");
            _modelPanel.AnswerRemoveQuestion(remove: false);
            Check("remove: answering 'Keep it' changes nothing", _pack!.Specimens.Count == scansBefore && File.Exists(boxSettings));
            _modelPanel.AskToRemove();
            _modelPanel.AnswerRemoveQuestion(remove: true);
            await Frames(2);
            Check("remove: answering 'Remove it' takes the scan out of the list and deletes its folder; the other scans and the downloads stay",
                _pack!.Specimens.Count == scansBefore - 1 && _pack.Specimens.All(s => s.Id != box.SpecimenId) && !Directory.Exists(boxFolder)
                && File.Exists(ballSettings) && File.Exists(boxFile) && _modelPanel.Model == null && _subjectLabel.Contains("removed from the pack"));
            _modelPanel.ShowTab(0);

            // ---- How long the surface takes to prepare for the largest real scan (nothing is written).
            _authoringOverride = false;
            LoadPack();
            Specimen? largest = _pack?.Specimens.FirstOrDefault(s => s.Id == "hip_bone_r_uncg") ?? _pack?.Specimens.FirstOrDefault();
            if (largest != null)
            {
                SelectInList(largest.Id);
                // A scan this size is read in the background.
                await ScanShown();
                await Frames(2);
                ulong started = Time.GetTicksMsec();
                EnsureSurface();
                await WaitForSurface();
                Check($"surface: prepared for '{largest.Id}' in {(Time.GetTicksMsec() - started) / 1000.0:0.0} s ({_surface?.PointCount ?? 0:N0} points, {_surface?.TriangleCount ?? 0:N0} triangles)", _surface != null);
                if (_surface is { } hipSurface)
                {
                    ulong mapFrom = Time.GetTicksMsec();
                    double hipRadius = SurfaceCurvature.RadiusFor(hipSurface, SurfaceCurvature.Detail.Medium);
                    float[] hipCurvature = await Task.Run(() => SurfaceCurvature.MeanCurvature(hipSurface, hipRadius));
                    int noValue = hipCurvature.Count(v => !float.IsFinite(v));
                    Check($"curvature: worked out for '{largest.Id}' in {(Time.GetTicksMsec() - mapFrom) / 1000.0:0.0} s, off the main thread ({SurfaceCurvature.Detail.Medium} detail, over {hipRadius:0.00} mm; colour full at r {1 / SurfaceCurvature.RangeOf(hipCurvature):0.00} mm; {noValue:N0} points with no value)",
                        noValue < hipCurvature.Length / 100);
                }

                // A line and an area on a real scan, as a student's own notes (kept in the temporary folder).
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                Vector2 middle = GetViewport().GetVisibleRect().Size * 0.5f;
                List<Vector2> onBone = new();
                foreach (Vector2 offset in new[] { new Vector2(-40f, -150f), new Vector2(20f, -40f), new Vector2(-30f, 120f), new Vector2(60f, 180f), new Vector2(0f, 0f), new Vector2(-80f, 40f) })
                    if (TryPickSurface(middle + offset, out _, out _)) onBone.Add(middle + offset);
                if (onBone.Count >= 4)
                {
                    _modelPanel.StartPicking(AnnotationKind.Line);
                    OnTap(onBone[0]);
                    OnTap(onBone[1]);
                    await WaitForSurface();
                    _modelPanel.Rename("A line on a real scan");
                    _modelPanel.StartPicking(AnnotationKind.Area);
                    OnTap(onBone[2]);
                    OnTap(onBone[2] + new Vector2(28f, 0f));
                    await WaitForSurface();
                    _modelPanel.Rename("An area on a real scan");
                    _modelPanel.StartPicking(AnnotationKind.Point);
                    OnTap(onBone[3]);
                    _modelPanel.Rename("A point");
                    await Frames(3);
                    Annotation? realLine = _modelPanel.AllAnnotations().FirstOrDefault(a => a.Kind == AnnotationKind.Line);
                    double straight = realLine == null ? 0 : V(realLine.Start).DistanceTo(V(realLine.Stop));
                    double along = realLine == null ? 0 : Enumerable.Range(1, realLine.Path.Count - 1).Sum(i => V(realLine.Path[i]).DistanceTo(V(realLine.Path[i - 1])));
                    Check($"annotations on a real scan: a line of {realLine?.Path.Count ?? 0} points, {along:0.0} mm along the surface for {straight:0.0} mm straight; an area and a point",
                        realLine != null && along >= straight && along < straight * 1.6 && _modelPanel.AllAnnotations().Count() == 3);
                    await Snapshot("model-6-real-scan");
                    _rig.ZoomBy(0.45f);
                    await ViewSettled();
                    await Snapshot("model-7-real-scan-close");
                }
            }

            // View panels (P1, VP-1); last but one, as its end opens another scan.
            await ViewPanelsSelfTest(Check);

            // Last, as it changes what is on show: choosing what the bar's find box found.
            await BarFindPickTest(Check);

            // The study mode's sessions, after everything else: they show one scan after another.
            await SessionSelfTest(Check);
        }
        finally
        {
            _authoringOverride = null;
            _notesFolderOverride = null;
            _mapStoreOverride = null;
            try { Directory.Delete(project, recursive: true); }
            catch (IOException) { }
        }

        LoadPack();
        Check("model self-test: the real pack was not touched",
            File.ReadAllText(Path.Combine(_packDirectory, "specimens.json")) == realRecords
            && Directory.GetFiles(_packDirectory, ModelSettingsStore.FileName, SearchOption.AllDirectories).SequenceEqual(realSettingsBefore));
    }

    /// <summary>The side line the status would show for a scan, without changing what is on show.</summary>
    private string DescribeSideFor(string specimenId)
    {
        Specimen? specimen = _pack?.Specimens.FirstOrDefault(s => s.Id == specimenId);
        Bone? bone = specimen == null ? null : _pack!.BoneById(specimen.Bone);
        return bone == null || bone.Side == Side.Midline ? "" : bone.Side.ToString();
    }

    /// <summary>For tests: the words of a menu's lines as it stands now.</summary>
    private List<string> MenuLineWords(int menu)
    {
        _bar.FillAll();
        return _bar.LinesOf(menu).Where(l => l.Kind is LineKind.Item or LineKind.Tick or LineKind.OneOf).Select(l => l.Text).ToList();
    }

    /// <summary>For tests: a line of a menu by its number, as it stands now.</summary>
    private BarLine? MenuLine(int menu, int id)
    {
        _bar.FillAll();
        return _bar.LinesOf(menu).FirstOrDefault(l => l.Id == id);
    }

    /// <summary>For tests: every node under a node.</summary>
    private static IEnumerable<Node> Descendants(Node under)
    {
        foreach (Node child in under.GetChildren())
        {
            yield return child;
            foreach (Node below in Descendants(child)) yield return below;
        }
    }
}
